using System; using NUnit.Framework;
namespace SnowboardAnywhere.Sim.Tests {
public class ZzProbe {
  [TearDown] public void R() => Moguls.Shape = MogulShape.Ported;
  // kinks: the slope change over e, per metre, grows as e shrinks only where the slope jumps
  static (double frac, double p999) Kinks(double deg) {
    double fy = -Math.Tan(deg*Math.PI/180); var a=new double[3]; var b=new double[3]; int n=0, k=0; var all=new System.Collections.Generic.List<double>();
    for (double y=0;y<60;y+=0.13) for (double x=0;x<60;x+=0.11) {
      double best=0;
      foreach (var (dx,dy) in new[]{(1.0,0.0),(0.0,1.0)}) {
        Moguls.mogulHeightGrad(x,y,1,0,fy,0,a);
        Moguls.mogulHeightGrad(x+0.02*dx,y+0.02*dy,1,0,fy,0,b); double c2=Math.Sqrt(Math.Pow(b[1]-a[1],2)+Math.Pow(b[2]-a[2],2))/0.02;
        Moguls.mogulHeightGrad(x+0.2*dx,y+0.2*dy,1,0,fy,0,b); double c20=Math.Sqrt(Math.Pow(b[1]-a[1],2)+Math.Pow(b[2]-a[2],2))/0.2;
        best=Math.Max(best, c2>3 && c2>2.5*c20 ? c2 : 0);
      }
      n++; if (best>0) k++; all.Add(best);
    }
    all.Sort(); return (k/(double)n, all[(int)(0.999*all.Count)]);
  }
  [Test] public void Crease() {
    foreach (var spec in new[]{"","variety=0.4","wander=0.15","skew=0.3","tight=0.7","shelf=0.7","shelf=0.7,tight=0.7,variety=0.4,wander=0.15,skew=0.3"})
    foreach (var deg in new[]{25.0,35.0}) {
      Moguls.Shape = MogulShape.Parse(spec); var (f,p)=Kinks(deg);
      TestContext.Out.WriteLine($"KINK {deg} [{spec}] share {f:P2} p99.9 {p:F1}/m");
    }
  }
}}
