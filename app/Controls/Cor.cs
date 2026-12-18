using Avalonia;

namespace GTerm.Controls;

/// <summary>
/// A classe de cor (azul, verde, roxo…, as do Theme.axaml) vinda do view model, num template:
/// com o Classes.x do XAML seria um booleano por cor. Trocar o valor tira a classe anterior.
/// </summary>
public static class Cor
{
    public static readonly AttachedProperty<string?> ClasseProperty =
        AvaloniaProperty.RegisterAttached<StyledElement, string?>("Classe", typeof(Cor));

    static Cor() => ClasseProperty.Changed.AddClassHandler<StyledElement, string?>((e, a) =>
    {
        if (a.OldValue.GetValueOrDefault() is { Length: > 0 } antiga) e.Classes.Remove(antiga);
        if (a.NewValue.GetValueOrDefault() is { Length: > 0 } nova) e.Classes.Add(nova);
    });

    public static string? GetClasse(StyledElement e) => e.GetValue(ClasseProperty);
    public static void SetClasse(StyledElement e, string? valor) => e.SetValue(ClasseProperty, valor);
}
