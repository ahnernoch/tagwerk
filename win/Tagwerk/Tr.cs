using System.Windows.Markup;
using Tagwerk.Core;

namespace Tagwerk;

/// <summary>Übersetzter Text in XAML: <c>Content="{local:Tr 'Neuer Termin'}"</c>.</summary>
[MarkupExtensionReturnType(typeof(string))]
public sealed class Tr : MarkupExtension
{
    public Tr() { }
    public Tr(string text) => Text = text;
    [ConstructorArgument("text")] public string Text { get; set; } = "";
    public override object ProvideValue(IServiceProvider sp) => L.T(Text);
}
