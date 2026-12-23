using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Mori {
 // Only the two rigs of the bundled avatar opt in. Keep the materials referenced by
 // VRM expressions intact and take the baseline after the standard desktop setup.
 internal sealed class AvatarFinish {
  const string Detail="SO1MATE_DETAIL";
  internal static bool SupportsSampleShading=>SystemInfo.graphicsShaderLevel>=50&&
   (SystemInfo.graphicsDeviceType==GraphicsDeviceType.Direct3D11||SystemInfo.graphicsDeviceType==GraphicsDeviceType.Direct3D12);
  readonly List<Surface> parts=new List<Surface>();
  bool enhanced,sampling;
  internal AvatarFinish(Transform model){
   var seen=new HashSet<Material>();
   foreach(var r in model.GetComponentsInChildren<Renderer>(true))
    foreach(var m in r.sharedMaterials){
     if(!m||!seen.Add(m)||m.shader.name!="VRM10/MToon10")continue;
     parts.Add(new Surface(m));
    }
  }
  internal void Apply(bool use,bool detail){
   if(enhanced==use&&sampling==detail)return;
   enhanced=use;sampling=detail;
   foreach(var part in parts)part.Apply(use,detail);
  }
  sealed class Surface {
   readonly Material m;
   readonly Color lit,shade,rim;
   readonly float power,lift,mix,toony,shift;
   readonly string key;
   internal Surface(Material material){
    m=material;key=m.name;
    lit=m.GetColor("_Color");shade=m.GetColor("_ShadeColor");rim=m.GetColor("_RimColor");
    power=m.GetFloat("_RimFresnelPower");lift=m.GetFloat("_RimLift");mix=m.GetFloat("_RimLightingMix");
    toony=m.GetFloat("_ShadingToonyFactor");shift=m.GetFloat("_ShadingShiftFactor");
   }
   internal void Apply(bool use,bool detail){
    if(!m)return;
    if(detail)m.EnableKeyword(Detail);else m.DisableKeyword(Detail);
    // Preserve mask art, expression overlays and the original eye highlights.
    if(key.Contains("01_海蓝长发"))
     Tune(use,new Color(.97f,.992f,1.018f),new Color(.76f,.81f,.965f),new Color(.115f,.238f,.312f),2.85f,.60f,-.04f);
    else if(key.Contains("02_奶油卫衣"))
     Tune(use,new Color(.979f,.969f,.954f),new Color(.836f,.82f,.874f),new Color(.048f,.063f,.088f),3.6f,.45f,-.055f);
    else if(key.Contains("03_面部")||key.Contains("嘴周与口腔"))
     Tune(use,new Color(.997f,.973f,.965f),new Color(.981f,.878f,.889f),new Color(.022f,.012f,.013f),4,.37f,.055f);
    else if(key.Contains("05_四肢"))
     Tune(use,new Color(.98f,.966f,.956f),new Color(.935f,.868f,.883f),new Color(.03f,.028f,.032f),4,.42f,-.025f);
   }
   void Tune(bool use,Color tint,Color shadow,Color edge,float fresnel,float hardness,float bias){
    m.SetColor("_Color",use?lit*tint:lit);
    m.SetColor("_ShadeColor",use?shade*shadow:shade);
    m.SetColor("_RimColor",use?edge:rim);
    m.SetFloat("_RimFresnelPower",use?fresnel:power);
    m.SetFloat("_RimLift",use?.025f:lift);
    m.SetFloat("_RimLightingMix",use?.25f:mix);
    m.SetFloat("_ShadingToonyFactor",use?hardness:toony);
    m.SetFloat("_ShadingShiftFactor",use?shift+bias:shift);
   }
  }
 }
}
