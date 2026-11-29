#nullable enable
using System;
using System.Collections.Generic;
using HVR.Basis.NDMF.ModularAvatar;
using nadena.dev.ndmf;
using nadena.dev.ndmf.localization;

[assembly: ExportsPlugin(typeof(BasisMAReactivePlugin))]
namespace HVR.Basis.NDMF.ModularAvatar
{
    /// Modular Avatar reactive components and menu items on Basis, through Vixxy and Basis Mesh Regions. See <see cref="MAReactiveConverter"/>.
    [RunsOnPlatforms("org.basisvr.basis-framework")]
    public class BasisMAReactivePlugin : Plugin<BasisMAReactivePlugin>
    {
        public override string QualifiedName => "dev.hai-vr.basis.ndmf.modular-avatar-reactive";
        public override string DisplayName => "Basis: Modular Avatar reactive components";

        private static readonly Localizer Localizer = new("en-US", () => new List<(string, Func<string, string>)>
        {
            ("en-US", key => key.EndsWith(":description") ? "{0}" : key.StartsWith("hvr.ma.") ? "Modular Avatar on Basis" : null!)
        });

        protected override void Configure()
        {
            InPhase(BuildPhase.Transforming)
                .BeforePlugin("nadena.dev.modular-avatar")
                .Run("Convert Modular Avatar reactive components to Vixxy", context =>
                {
                    var converter = new MAReactiveConverter(context.AvatarRootObject, asset => context.AssetSaver.SaveAsset(asset));
                    converter.Convert();
                    foreach (var message in converter.Report.Messages)
                    {
                        var severity = message.Severity switch
                        {
                            MAReactiveSeverity.Error => ErrorSeverity.Error,
                            MAReactiveSeverity.Warning => ErrorSeverity.NonFatal,
                            _ => ErrorSeverity.Information,
                        };
                        if (message.Reference != null) ErrorReport.ReportError(Localizer, severity, "hvr.ma." + message.Key, message.Text, message.Reference);
                        else ErrorReport.ReportError(Localizer, severity, "hvr.ma." + message.Key, message.Text);
                    }
                });
        }
    }
}
