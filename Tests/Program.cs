using System; using System.Collections.Generic; using System.Linq; using LaserRD.Core; using System.IO;
// Tests hors SolidWorks de LaserRD - Phoebus du F.L.A.L.
class P { static void Main(string[] a) {
  var pieces = new List<Polyline2D> {
    new Polyline2D(new[]{new Vec2(60,0), new Vec2(60,40)}), new Polyline2D(new[]{new Vec2(0,0), new Vec2(60,0)}),
    new Polyline2D(new[]{new Vec2(0,40), new Vec2(0,0)}),   new Polyline2D(new[]{new Vec2(0,40), new Vec2(60,40)}) };
  var c = new List<Vec2>(); for (int i=0;i<=72;i++){double t=2*Math.PI*i/72; c.Add(new Vec2(30+5*Math.Cos(t),20+5*Math.Sin(t)));}
  pieces.Add(new Polyline2D(c));
  var cut = Geometry2D.OrderForCutting(Geometry2D.ApplyKerf(Geometry2D.Chain(pieces), 0.135, KerfSide.Out, true));
  // gravure de surface : carré 10x10 avec un trou carré 4x4, pas 1 mm
  var sq = new List<Polyline2D>{ new Polyline2D(new[]{new Vec2(5,25),new Vec2(15,25),new Vec2(15,35),new Vec2(5,35)}, true),
                                 new Polyline2D(new[]{new Vec2(8,28),new Vec2(12,28),new Vec2(12,32),new Vec2(8,32)}, true) };
  var eng = Geometry2D.Hatch(sq, 1.0);
  Console.WriteLine($"hachures: {eng.Count} segments ; ligne 4 : {eng[4].Start} -> {eng[4].End} ; ligne 5 : {eng[5].Start} -> {eng[5].End}");
  var b = Geometry2D.Bounds(eng.Concat(cut));
  foreach (var (mode, anc, name) in new[]{ (StartMode.MachineZero, Anchor.TopLeft, "absolu"), (StartMode.CurrentPosition, Anchor.TopLeft, "actuelle_hautgauche"), (StartMode.UserOrigin, Anchor.Center, "origine_centre") }) {
    var tr = RuidaWriter.MachineTransform(b, true, true, mode, anc);
    var layers = new List<RuidaLayer>{
      new RuidaLayer{ SpeedMmPerS=200, MaxPowerPercent=15, MinPowerPercent=15, Color=0xFF0000, Paths=RuidaWriter.Transform(eng,tr)},
      new RuidaLayer{ SpeedMmPerS=20, MaxPowerPercent=100, MinPowerPercent=100, Paths=Enumerable.Repeat(RuidaWriter.Transform(cut,tr),2).SelectMany(x=>x).ToList()} };
    var w = new RuidaWriter{ Start = mode }; w.Save(name+".rd", layers);
    File.WriteAllBytes(name+".bin", new RuidaWriter{ Start = mode }.BuildPlain(layers));
    var bb = Geometry2D.Bounds(layers.SelectMany(l=>l.Paths));
    Console.WriteLine($"{name}: bbox machine ({bb[0]:0.###},{bb[1]:0.###})-({bb[2]:0.###},{bb[3]:0.###})");
  }
}}
