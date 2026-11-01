using System;
using System.Data;
using System.Data.Common;
using System.Globalization;
using System.Security.Cryptography;
using System.Threading.Tasks;
using InfiniteWorld.Core;

namespace InfiniteWorld.Persistence
{
    /// <summary>SQLite dialect, injected ADO.NET provider. Owns only IWE metadata/fixture data.</summary>
    public sealed class SqliteWorldPersistence : IWorldPersistenceProvider, IDisposable
    {
        public const int SchemaVersion = 1;
        private readonly object gate = new object();
        private readonly DbConnection connection;
        private readonly WorldConfiguration config;
        private readonly string generatorVersion;
        private bool disposed;
        public SqliteWorldPersistence(Func<DbConnection> connectionFactory, WorldConfiguration config, string generatorVersion)
        {
            this.config = config ?? throw new ArgumentNullException("config");
            if (connectionFactory == null) throw new ArgumentNullException("connectionFactory");
            if (string.IsNullOrWhiteSpace(generatorVersion)) throw new ArgumentException("Generator version required.");
            this.generatorVersion = generatorVersion;
            connection = connectionFactory();
            if (connection == null) throw new ArgumentException("Connection factory returned null.");
            try
            {
                connection.Open();
                Execute("PRAGMA busy_timeout=5000"); Execute("PRAGMA journal_mode=WAL"); Execute("PRAGMA synchronous=FULL");
                using (var command = Command("PRAGMA quick_check"))
                    if (Convert.ToString(command.ExecuteScalar(), CultureInfo.InvariantCulture) != "ok") throw new InvalidOperationException("SQLite integrity check failed.");
                Initialize();
            }
            catch { connection.Dispose(); throw; }
        }
        private DbCommand Command(string sql, DbTransaction transaction = null)
        {
            var command = connection.CreateCommand(); command.CommandText = sql; command.Transaction = transaction; return command;
        }
        private static void Add(DbCommand command, string name, DbType type, object value)
        {
            var p = command.CreateParameter(); p.ParameterName = name; p.DbType = type; p.Value = value; command.Parameters.Add(p);
        }
        private void Execute(string sql) { using (var command = Command(sql)) command.ExecuteNonQuery(); }
        private void Initialize()
        {
            using (var tx = connection.BeginTransaction())
            {
                using (var command = Command("CREATE TABLE IF NOT EXISTS iwe_world (id INTEGER PRIMARY KEY CHECK(id=1), schema_version INTEGER NOT NULL, world_id TEXT NOT NULL, seed INTEGER NOT NULL, region_size INTEGER NOT NULL, chunk_size INTEGER NOT NULL, generator TEXT NOT NULL)", tx)) command.ExecuteNonQuery();
                bool exists;
                using (var command = Command("SELECT schema_version,world_id,seed,region_size,chunk_size,generator FROM iwe_world WHERE id=1", tx))
                using (var reader = command.ExecuteReader())
                {
                    exists = reader.Read();
                    if (exists && (reader.GetInt32(0) != SchemaVersion || reader.GetString(1) != config.WorldId || reader.GetInt64(2) != config.Seed ||
                        reader.GetInt32(3) != config.RegionSize || reader.GetInt32(4) != config.ChunkSize || reader.GetString(5) != generatorVersion))
                        throw new InvalidOperationException("IWE database schema/world/seed/dimensions/generator mismatch. Migration required; data was not loaded.");
                }
                if (exists)
                {
                    using (var command = Command("SELECT count(*) FROM sqlite_master WHERE type='table' AND name='iwe_region'", tx))
                        if (Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) != 1)
                            throw new InvalidOperationException("IWE region table is missing. Refusing silent regeneration of an existing world.");
                }
                if (!exists)
                {
                    using (var command = Command("INSERT INTO iwe_world VALUES(1,@schema,@world,@seed,@region,@chunk,@generator)", tx))
                    {
                        Add(command,"@schema",DbType.Int32,SchemaVersion); Add(command,"@world",DbType.String,config.WorldId); Add(command,"@seed",DbType.Int64,config.Seed);
                        Add(command,"@region",DbType.Int32,config.RegionSize); Add(command,"@chunk",DbType.Int32,config.ChunkSize); Add(command,"@generator",DbType.String,generatorVersion); command.ExecuteNonQuery();
                    }
                }
                using (var command = Command("CREATE TABLE IF NOT EXISTS iwe_region (x INTEGER NOT NULL,z INTEGER NOT NULL,seed INTEGER NOT NULL,generator TEXT NOT NULL,payload BLOB NOT NULL,checksum BLOB NOT NULL,PRIMARY KEY(x,z))", tx)) command.ExecuteNonQuery();
                tx.Commit();
            }
        }
        public Task<WorldRegion> LoadAsync(RegionCoordinate region)
        {
            return Task.Run(() =>
            {
                lock (gate)
                {
                    RequireOpen();
                    using (var command = Command("SELECT seed,generator,length(payload),payload,checksum FROM iwe_region WHERE x=@x AND z=@z"))
                    {
                        Add(command,"@x",DbType.Int64,region.X); Add(command,"@z",DbType.Int64,region.Z);
                        using (var reader = command.ExecuteReader())
                        {
                            if (!reader.Read()) return null;
                            if (reader.GetInt64(0) != config.Seed || reader.GetString(1) != generatorVersion || reader.GetInt64(2) > WorldRegion.MaxPayloadBytes) throw new InvalidOperationException("Incompatible or oversized region data.");
                            var bytes = (byte[])reader[3]; var expected = (byte[])reader[4];
                            var actual = Hash(bytes);
                            if (actual.Length != expected.Length) throw new InvalidOperationException("Region checksum failed.");
                            for (int i = 0; i < actual.Length; i++) if (actual[i] != expected[i]) throw new InvalidOperationException("Region checksum failed.");
                            return new WorldRegion(region, config.Seed, generatorVersion, bytes);
                        }
                    }
                }
            });
        }
        public Task SaveAsync(WorldRegion region)
        {
            if (region == null) throw new ArgumentNullException("region");
            if (region.Seed != config.Seed || region.GeneratorVersion != generatorVersion) throw new InvalidOperationException("Cannot save foreign region data.");
            return Task.Run(() =>
            {
                lock (gate)
                {
                    RequireOpen(); var bytes = region.GetPayload();
                    using (var tx = connection.BeginTransaction())
                    using (var command = Command("INSERT OR REPLACE INTO iwe_region (x,z,seed,generator,payload,checksum) VALUES (@x,@z,@seed,@generator,@payload,@checksum)", tx))
                    {
                        Add(command,"@x",DbType.Int64,region.Coordinate.X); Add(command,"@z",DbType.Int64,region.Coordinate.Z);
                        Add(command,"@seed",DbType.Int64,region.Seed); Add(command,"@generator",DbType.String,region.GeneratorVersion);
                        Add(command,"@payload",DbType.Binary,bytes); Add(command,"@checksum",DbType.Binary,Hash(bytes));
                        command.ExecuteNonQuery(); tx.Commit();
                    }
                }
            });
        }
        private static byte[] Hash(byte[] bytes) { using (var sha = SHA256.Create()) return sha.ComputeHash(bytes); }
        private void RequireOpen() { if (disposed) throw new ObjectDisposedException("SqliteWorldPersistence"); }
        public void Dispose() { lock (gate) { if (!disposed) { disposed = true; connection.Dispose(); } } }
    }
}
