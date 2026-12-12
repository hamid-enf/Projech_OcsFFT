using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core
{
    internal static class StudioAppearanceSettingsTests
    {
        public static void Run()
        {
            var config=AppConfig.Defaults(); var studio=config.CircuitLabAppearance;
            studio.StudioLightingId="warm"; studio.StudioExposure=1.25; studio.StudioAccent=.7;
            studio.StudioMotion=false; studio.StudioDetails=false;
            studio.SurfacePresetId="walnut"; studio.BackgroundPresetId="warm-studio";
            studio.UseCustomSurfacePalette=true; studio.CustomMatHex="#123456";
            var loaded=AppConfig.FromDict(Json.Read(Json.Write(config.ToDict()))).CircuitLabAppearance;
            SelfTestHost.Check(loaded.StudioLightingId=="warm"&&loaded.StudioExposure==1.25&&loaded.StudioAccent==.7
                &&!loaded.StudioMotion&&!loaded.StudioDetails,"studio: light/exposure/accent/reduced-motion choices survive config JSON");
            SelfTestHost.Check(loaded.SurfacePresetId=="walnut"&&loaded.BackgroundPresetId=="warm-studio"
                &&loaded.UseCustomSurfacePalette&&loaded.CustomMatHex=="#123456","studio: existing finishes/backgrounds/custom colours remain intact");
            var old=CircuitLabAppearanceSettings.FromDict(new Dictionary<string,object> {{"surface_preset_id","maple"}});
            SelfTestHost.Check(old.StudioLightingId=="precision"&&old.StudioExposure==1&&old.StudioAccent==.45
                &&old.StudioMotion&&old.StudioDetails&&old.SurfacePresetId=="maple","studio: legacy settings retain their finish and acquire valid studio defaults");
            var invalid=CircuitLabAppearanceSettings.FromDict(new Dictionary<string,object>
                {{"studio_lighting","unknown"},{"studio_exposure",double.NaN},{"studio_accent",double.PositiveInfinity}});
            SelfTestHost.Check(invalid.StudioLightingId=="precision"&&invalid.StudioExposure==1&&invalid.StudioAccent==.45,
                "studio: unknown profile/nonfinite settings are repaired rather than breaking startup");
            invalid.StudioExposure=100; invalid.StudioAccent=-5; invalid.ToDict();
            SelfTestHost.Check(invalid.StudioExposure==1.45&&invalid.StudioAccent==0,"studio: programmatic out-of-range values are bounded before saving");
            foreach(string id in new[]{"precision","warm","night","gallery"})
            {
                var value=CircuitLabAppearanceSettings.FromDict(new Dictionary<string,object> {{"studio_lighting",id}});
                SelfTestHost.Check(value.StudioLightingId==id,"studio: supported lighting profile remains selectable: "+id);
            }
        }
    }
}
