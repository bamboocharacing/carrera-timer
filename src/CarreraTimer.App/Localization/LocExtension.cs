using System.Windows.Data;
using System.Windows.Markup;

namespace CarreraTimer.App.Localization;

/// <summary>Binds a property to a localized text: {l:Loc Key}.</summary>
public sealed class LocExtension(string key) : MarkupExtension
{
    public override object ProvideValue(IServiceProvider serviceProvider) =>
        new Binding($"[{key}]") { Source = Localizer.Instance, Mode = BindingMode.OneWay }.ProvideValue(serviceProvider);
}
