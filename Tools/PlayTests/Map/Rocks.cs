using System.Collections.Generic; using System.Linq; using System.Text; using UnityEngine; using Mountain;
// Every instanced piece against the drawn snow, by material.
public static class Rocks {
 static float G(Vector3 w){ float h=MountainShape.Height(w.x,w.z); return SnowSurface.Raycast(new Vector3(w.x,h+12f,w.z),Vector3.down,out var hit,40f)?hit.point.y:h; }
 public static string Run(string root){
  Physics.SyncTransforms(); var sb=new StringBuilder(); var ins=GameObject.Find(root+" (instanced)").GetComponent<TreeInstancer>(); var all=new List<(float least,float side,float tall,Vector3 at,string mat)>();
  foreach(var b in ins.batches){ var v=b.mesh.vertices; int step=Mathf.Max(1,v.Length/500); var mb=b.mesh.bounds; string mat=b.materials[0]?b.materials[0].name:"?"; if(mb.size.magnitude>12f) continue;
   foreach(var c in b.cells) foreach(var m in c.matrices){ var mid=m.MultiplyPoint3x4(mb.center); var pts=new List<Vector3>(); for(int i=0;i<v.Length;i+=step) pts.Add(m.MultiplyPoint3x4(v[i])); var lo=pts.Aggregate(Vector3.Min); var hi=pts.Aggregate(Vector3.Max); float reach=Mathf.Min(hi.x-lo.x,hi.z-lo.z)*0.25f; var low=new Vector3?[12]; float top=-99; foreach(var w in pts){ var o=new Vector2(w.x-mid.x,w.z-mid.z); if(o.magnitude<reach) continue; int s=Mathf.Clamp((int)((Mathf.Atan2(o.y,o.x)/(2*Mathf.PI)+0.5f)*12),0,11); if(low[s]==null||w.y<low[s].Value.y) low[s]=w; }
    float least=1e9f,side=-1e9f; foreach(var w in low) if(w!=null){ float q=w.Value.y-G(w.Value); least=Mathf.Min(least,q); side=Mathf.Max(side,q);} top=hi.y-G(mid); all.Add((least,side,top,mid,mat+" "+b.mesh.name)); } }
  foreach(var g in all.GroupBy(a=>a.mat.Split(' ')[0])) sb.Append($"{g.Key}: {g.Count()}, side up >0.05 {g.Count(a=>a.side>0.05f)}, >0.3 {g.Count(a=>a.side>0.3f)}, >1 {g.Count(a=>a.side>1f)}, in the air {g.Count(a=>a.least>0)}, all buried {g.Count(a=>a.tall<0.05f)}\n");
  foreach(var g in all.GroupBy(a=>a.mat.Split(' ')[0])) foreach(var a in g.OrderByDescending(a=>a.side).Take(8)) sb.Append($"  {a.mat}: side {a.side:0.0} least {a.least:0.0} at {a.at.x:0},{a.at.y:0},{a.at.z:0}\n");
  return sb.ToString(); } }
