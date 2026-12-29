using System;
namespace InfiniteWorld.Generation
{
 /// <summary>
 /// What limits the view apart from the chosen distance: the far plane of the camera and fog.
 /// The game derives its far plane from the fog and never exceeds 2,800 blocks. Free of Unity.
 /// </summary>
 public static class LodVisibility
 {
  /// <summary>Largest far plane of the unchanged game.</summary>
  public const double GameFarClip=2800;
  /// <summary>Room behind the last drawn block.</summary>
  public const double Margin=256;
  /// <summary>Exponent at which fog hides everything; the same value the game uses for its far plane.</summary>
  public const double Opaque=6;
  /// <summary>Exponent at the chosen distance with adapted fog: about a tenth of the light still arrives.</summary>
  public const double Horizon=2.3;
  /// <summary>Exponential density the game gives its shaders for its fog value 0..1.</summary>
  public static double Density(double fog){fog=Math.Max(0,fog);return fog*fog*fog;}
  /// <summary>Share of light that passes fog of this density.</summary>
  public static double Transmission(double density,double distance){return Math.Exp(-Math.Max(0,density)*Math.Max(0,distance));}
  /// <summary>
  /// Haze of clear air never closes the view before the chosen distance. weather is the additional fog of the
  /// present weather (0..1): real fog and storms keep exactly the density of the game.
  /// </summary>
  public static double Adapted(double density,double weather,int radius){if(radius<=0)return density;double limit=Math.Min(density,Horizon/radius),t=Math.Max(0,Math.Min(1,(weather-.08)/.08));t=t*t*(3-2*t);return limit+(density-limit)*t;}
  /// <summary>Distance behind which fog hides everything.</summary>
  public static double Reach(double density){return density<=1e-9?1e9:Opaque/density+400;}
  /// <summary>Distance that can be seen: the chosen one, unless fog ends the view earlier.</summary>
  public static double Effective(int radius,double density){return Math.Min(radius,Reach(density));}
  /// <summary>Far plane that never cuts the distant view and is no further away than anything visible.</summary>
  public static double FarClip(double game,int radius,double density){return Math.Max(game,Math.Min(radius+Margin,Reach(density)));}
  /// <summary>A far plane limits depth, not distance: how far one sees at an angle from the middle of the picture.</summary>
  public static double AtAngle(double depth,double degrees){return depth/Math.Max(.05,Math.Cos(degrees*Math.PI/180));}
 }
}
