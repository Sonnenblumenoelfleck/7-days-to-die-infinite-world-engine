// Executes only the installed b10 WaterValue arithmetic, no world or Unity graphics.
using System;using System.Reflection;
class TestNativeWaterFraction
{
 static void Main(string[] args){var assembly=Assembly.LoadFrom(args[0]);var owner=assembly.GetType("InfiniteWorld.Terrain.Experiment.NativeHydrology",true);var type=owner.GetNestedType("ColumnPlan",BindingFlags.NonPublic);var method=owner.GetMethod("WaterAt",BindingFlags.NonPublic|BindingFlags.Static);int checks=0;
  foreach(double fraction in new[]{.01,.1,.25,.5,.75,.99}){var plan=Activator.CreateInstance(type);type.GetField("Wet").SetValue(plan,true);type.GetField("WaterHeight").SetValue(plan,40+fraction);object value=method.Invoke(null,new[]{plan,(object)40});float observed=(float)value.GetType().GetMethod("GetMassPercent").Invoke(value,null);if(Math.Abs(observed-fraction)>.001)throw new Exception("Native water fraction expected="+fraction+" observed="+observed);checks++;}
  Console.WriteLine("PASS actual b10 water fraction arithmetic checks="+checks+" Unity world/render not initialized");
 }
}
