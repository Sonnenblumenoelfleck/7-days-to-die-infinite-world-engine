# Seeds of destroyed plants

A player who destroys a growing plant gets back **exactly one** item: the seed it was planted from, whatever its progress. It lies at the place of the plant for ten minutes.

| What happens | Who decides | Result |
|---|---|---|
| A player harvests a ripe plant | the game | harvest and seeds exactly as in the game; nothing in addition |
| A player destroys a growing plant, also a damaged or frozen one | IWE server | 1 original seed |
| The plant falls because its ground is gone, explosions, zombies, the server itself | the game | no seed |
| A plant dies of cold (with seasonal farming) | nobody takes it away | the block stays; a player who removes it gets the seed |
| Wild mushrooms, grass | the game | as in the game |
| Planted trees from the second stage | the game | wood and saplings as in the game |

## Why the server

In the game the computer of the player gives the seed. Two players who strike at the same moment can then both get one, and a setting of the world for seeds can change the number.
With IWE the server gives it when it really takes the block away. Afterwards the place is empty, so a second strike, a repeated message or another player finds no plant.

After the handshake the server tells each client that it does this (`IweSeedPackage`). From then on this client gives no seed for growing plants, and only then the server gives one. So there is never none and never two.
A single-player world has no such server and behaves as in the game, which also gives one seed there.

## Which seed

No list of names. IWE reads the stages of all plants from the blocks of the world: the seed is the first stage of the chain, if the game gives something back for a destroyed plant and players can have that first stage.
In V3.4 these are 17 seeds and 31 stages: corn, super corn, potato, coffee, cotton, mushroom, yucca, aloe, blueberry, goldenrod, chrysanthemum, hop, pumpkin, snowberry, and the first stage of oak, mountain pine and winter pine.
For the winter pine the game itself names the sapling of the mountain pine; IWE gives back the winter pine.

New plants need nothing. Exceptions: block property `IWE_Seed="name of a seed"`, or `none`. It counts for its stage and the later ones.

If the function of the game does not fit any more after an update, only this part is switched off and the game gives its seeds as before.

## Tests

```
tools/test-seed-return.sh
tools/test-native-server.sh --probe seeds
```

On the real server, with the function that receives the changes of players:

| Step | Result |
|---|---|
| Each of the 31 stages destroyed once | 1 seed of its own kind, can be planted again |
| One corn: twice in one message, then by a second player, then again | 1 seed |
| 25 potatoes in one message | 25 seeds |
| Corn killed by frost | 1 seed; the next plant at the same place starts at 0 % without stress |
| Player who was not told, server, ripe plant, wild mushroom, stone, next stage | none from the server |
| List the client would use | growing: no seed; ripe: unchanged |

The player was only an identity. Not tested: two real players, tools and animation in the client.
