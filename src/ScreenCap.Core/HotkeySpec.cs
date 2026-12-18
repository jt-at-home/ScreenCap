using System.Text;

namespace ScreenCap.Core;

/// <summary>
/// X11 modifier masks as defined by X.h.
/// </summary>
[Flags]
public enum HotkeyModifiers : uint
{
    None = 0,
    Shift = 1,
    Control = 4,
    Alt = 8,
    Super = 64
}

/// <summary>
/// A validated hotkey such as "Ctrl+Shift+S".
/// </summary>
public sealed record HotkeySpec(HotkeyModifiers Modifiers, string Key, string KeysymName)
{
    public const string Default = "Ctrl+Shift+S";

    private static readonly Dictionary<string, string> SpecialKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        ["printscreen"] = "Print",
        ["print"] = "Print",
        ["esc"] = "Escape",
        ["escape"] = "Escape",
        ["pageup"] = "PageUp",
        ["pgup"] = "PageUp",
        ["pagedown"] = "PageDown",
        ["pgdn"] = "PageDown",
        ["enter"] = "Enter",
        ["return"] = "Enter",
        ["backspace"] = "Backspace",
        ["space"] = "Space",
        ["tab"] = "Tab",
        ["insert"] = "Insert",
        ["ins"] = "Insert",
        ["delete"] = "Delete",
        ["del"] = "Delete",
        ["home"] = "Home",
        ["end"] = "End",
        ["left"] = "Left",
        ["right"] = "Right",
        ["up"] = "Up",
        ["down"] = "Down",
        ["pause"] = "Pause",
        ["menu"] = "Menu",
        ["scrolllock"] = "ScrollLock",
        ["numlock"] = "NumLock"
    };

    private static readonly Dictionary<string, string> KeysymNames = new(StringComparer.Ordinal)
    {
        ["Print"] = "Print",
        ["Escape"] = "Escape",
        ["PageUp"] = "Prior",
        ["PageDown"] = "Next",
        ["Enter"] = "Return",
        ["Backspace"] = "BackSpace",
        ["Space"] = "space",
        ["Tab"] = "Tab",
        ["Insert"] = "Insert",
        ["Delete"] = "Delete",
        ["Home"] = "Home",
        ["End"] = "End",
        ["Left"] = "Left",
        ["Right"] = "Right",
        ["Up"] = "Up",
        ["Down"] = "Down",
        ["Pause"] = "Pause",
        ["Menu"] = "Menu",
        ["ScrollLock"] = "Scroll_Lock",
        ["NumLock"] = "Num_Lock"
    };

    public static HotkeySpec Parse(string? text)
    {
        if (!TryParse(text, out var spec, out var error))
        {
            throw new FormatException(error);
        }

        return spec!;
    }

    public static bool TryParse(string? text, out HotkeySpec? spec, out string error)
    {
        spec = null;
        error = string.Empty;

        if (string.IsNullOrWhiteSpace(text))
        {
            error = "The hotkey is empty.";
            return false;
        }

        var parts = text.Split('+', StringSplitOptions.TrimEntries);
        if (parts.Any(string.IsNullOrEmpty))
        {
            error = "The hotkey contains an empty part. Use a form such as Ctrl+Shift+S.";
            return false;
        }

        var modifiers = HotkeyModifiers.None;
        for (var i = 0; i < parts.Length - 1; i++)
        {
            if (!TryParseModifier(parts[i], out var modifier))
            {
                error = $"'{parts[i]}' is not a modifier. Use Ctrl, Alt, Shift or Super.";
                return false;
            }

            if ((modifiers & modifier) != 0)
            {
                error = $"The modifier '{parts[i]}' appears more than once.";
                return false;
            }

            modifiers |= modifier;
        }

        var keyCandidate = parts[^1];
        if (TryParseModifier(keyCandidate, out _))
        {
            error = "A non-modifier key is required, for example Ctrl+Shift+S.";
            return false;
        }

        if (!TryCanonicalizeKey(keyCandidate, out var key, out var keysym))
        {
            error = $"'{keyCandidate}' is not a supported key.";
            return false;
        }

        spec = new HotkeySpec(modifiers, key, keysym);
        error = string.Empty;
        return true;
    }

    public uint X11Modifiers => (uint)Modifiers;

    /// <summary>
    /// The hotkey in the XDG shortcuts trigger format used by the
    /// GlobalShortcuts portal, for example "CTRL+SHIFT+s" or "LOGO+Print".
    /// </summary>
    public string ToXdgTrigger()
    {
        var builder = new StringBuilder();

        if ((Modifiers & HotkeyModifiers.Control) != 0) builder.Append("CTRL+");
        if ((Modifiers & HotkeyModifiers.Alt) != 0) builder.Append("ALT+");
        if ((Modifiers & HotkeyModifiers.Shift) != 0) builder.Append("SHIFT+");
        if ((Modifiers & HotkeyModifiers.Super) != 0) builder.Append("LOGO+");

        builder.Append(KeysymName);
        return builder.ToString();
    }

    /// <summary>
    /// The hotkey in the accelerator syntax used by Cinnamon/Muffin keybindings,
    /// for example "&lt;Primary&gt;&lt;Shift&gt;s" or "&lt;Super&gt;Print".
    /// Only the modifiers are spelled out; the key is the X11 keysym name.
    /// </summary>
    public string ToCinnamonAccelerator()
    {
        var builder = new StringBuilder();

        if ((Modifiers & HotkeyModifiers.Control) != 0) builder.Append("<Primary>");
        if ((Modifiers & HotkeyModifiers.Alt) != 0) builder.Append("<Alt>");
        if ((Modifiers & HotkeyModifiers.Shift) != 0) builder.Append("<Shift>");
        if ((Modifiers & HotkeyModifiers.Super) != 0) builder.Append("<Super>");

        builder.Append(KeysymName);
        return builder.ToString();
    }

    public override string ToString()
    {
        var builder = new StringBuilder();

        if ((Modifiers & HotkeyModifiers.Control) != 0) builder.Append("Ctrl+");
        if ((Modifiers & HotkeyModifiers.Alt) != 0) builder.Append("Alt+");
        if ((Modifiers & HotkeyModifiers.Shift) != 0) builder.Append("Shift+");
        if ((Modifiers & HotkeyModifiers.Super) != 0) builder.Append("Super+");
        builder.Append(Key);

        return builder.ToString();
    }

    private static bool TryParseModifier(string text, out HotkeyModifiers modifier)
    {
        switch (text.Trim().ToLowerInvariant())
        {
            case "ctrl":
            case "control":
                modifier = HotkeyModifiers.Control;
                return true;
            case "alt":
                modifier = HotkeyModifiers.Alt;
                return true;
            case "shift":
                modifier = HotkeyModifiers.Shift;
                return true;
            case "super":
            case "meta":
            case "win":
                modifier = HotkeyModifiers.Super;
                return true;
            default:
                modifier = HotkeyModifiers.None;
                return false;
        }
    }

    private static bool TryCanonicalizeKey(string text, out string key, out string keysym)
    {
        key = string.Empty;
        keysym = string.Empty;

        if (text.Length == 1)
        {
            var c = text[0];
            if (char.IsAsciiLetter(c))
            {
                key = char.ToUpperInvariant(c).ToString();
                keysym = char.ToLowerInvariant(c).ToString();
                return true;
            }

            if (char.IsAsciiDigit(c))
            {
                key = c.ToString();
                keysym = c.ToString();
                return true;
            }
        }

        if (text.Length is >= 2 and <= 3 && (text[0] is 'f' or 'F') &&
            int.TryParse(text[1..], out var functionKey) && functionKey is >= 1 and <= 24)
        {
            key = $"F{functionKey}";
            keysym = key;
            return true;
        }

        if (!SpecialKeys.TryGetValue(text, out var canonical))
        {
            return false;
        }

        key = canonical;
        keysym = KeysymNames.TryGetValue(canonical, out var x11Name) ? x11Name : canonical;
        return true;
    }
}
