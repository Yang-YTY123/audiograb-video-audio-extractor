namespace AudioGrab.Localization;

/// <summary>
/// A user-facing message that can be re-resolved after the interface language changes.
/// Key-based messages are translated through <see cref="Loc"/>; Raw text is reserved for
/// technical details supplied by the OS or a decoder and is never used for app copy.
/// </summary>
public sealed class LocalizedText
{
    private readonly string? _literal;

    public LocalizedText(string key, params object?[] args)
    {
        Key = key ?? throw new ArgumentNullException(nameof(key));
        Args = args ?? Array.Empty<object?>();
    }

    private LocalizedText(string literal)
    {
        _literal = literal;
        Args = Array.Empty<object?>();
    }

    public string? Key { get; }
    public object?[] Args { get; }

    public static LocalizedText Raw(string text) => new(text ?? string.Empty);

    public string Resolve() => _literal ?? Loc.T(Key!, Args);

    public override string ToString() => Resolve();
}
