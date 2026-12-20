namespace OsuBeatOverlay.Core.Services;

[Flags]
public enum HotkeyModifiers : uint
{
    None = 0x0000,
    Alt = 0x0001,
    Control = 0x0002,
    Shift = 0x0004,
    Win = 0x0008,
    NoRepeat = 0x4000,
}

public sealed record ParsedHotkey(HotkeyModifiers Modifiers, uint VirtualKey, string NormalizedText);

public static class HotkeyParser
{
    private static readonly Dictionary<string, uint> NamedKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        ["F1"] = 0x70, ["F2"] = 0x71, ["F3"] = 0x72, ["F4"] = 0x73,
        ["F5"] = 0x74, ["F6"] = 0x75, ["F7"] = 0x76, ["F8"] = 0x77,
        ["F9"] = 0x78, ["F10"] = 0x79, ["F11"] = 0x7A, ["F12"] = 0x7B,
        ["Insert"] = 0x2D, ["Delete"] = 0x2E, ["Home"] = 0x24, ["End"] = 0x23,
        ["PageUp"] = 0x21, ["PageDown"] = 0x22, ["Tab"] = 0x09, ["Space"] = 0x20,
        ["`"] = 0xC0, ["Backquote"] = 0xC0, ["Oem3"] = 0xC0,
        ["-"] = 0xBD, ["="] = 0xBB, ["["] = 0xDB, ["]"] = 0xDD,
        ["\\"] = 0xDC, [";"] = 0xBA, ["'"] = 0xDE, [","] = 0xBC, ["."] = 0xBE, ["/"] = 0xBF,
    };

    public static bool TryParse(string? hotkeyText, out ParsedHotkey? parsed)
    {
        parsed = null;
        if (string.IsNullOrWhiteSpace(hotkeyText))
            return false;

        var parts = hotkeyText.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0)
            return false;

        var modifiers = HotkeyModifiers.None;
        uint vk = 0;
        string? keyDisplay = null;

        foreach (var rawPart in parts)
        {
            var part = rawPart.Trim();
            if (part.Equals("Ctrl", StringComparison.OrdinalIgnoreCase) ||
                part.Equals("Control", StringComparison.OrdinalIgnoreCase))
            {
                modifiers |= HotkeyModifiers.Control;
            }
            else if (part.Equals("Alt", StringComparison.OrdinalIgnoreCase))
            {
                modifiers |= HotkeyModifiers.Alt;
            }
            else if (part.Equals("Shift", StringComparison.OrdinalIgnoreCase))
            {
                modifiers |= HotkeyModifiers.Shift;
            }
            else if (part.Equals("Win", StringComparison.OrdinalIgnoreCase) ||
                     part.Equals("Meta", StringComparison.OrdinalIgnoreCase))
            {
                modifiers |= HotkeyModifiers.Win;
            }
            else
            {
                if (vk != 0)
                    return false; // Duplicate main key

                if (NamedKeys.TryGetValue(part, out var namedVk))
                {
                    vk = namedVk;
                    keyDisplay = part.StartsWith("F", StringComparison.OrdinalIgnoreCase) && part.Length <= 3
                        ? part.ToUpperInvariant()
                        : (part.Equals("Backquote", StringComparison.OrdinalIgnoreCase) || part.Equals("Oem3", StringComparison.OrdinalIgnoreCase) ? "`" : part);
                }
                else if (part.Length == 1)
                {
                    var ch = char.ToUpperInvariant(part[0]);
                    if ((ch >= 'A' && ch <= 'Z') || (ch >= '0' && ch <= '9'))
                    {
                        vk = ch;
                        keyDisplay = ch.ToString();
                    }
                    else
                    {
                        return false;
                    }
                }
                else
                {
                    return false;
                }
            }
        }

        if (vk == 0 || keyDisplay is null)
            return false;

        // Require at least a modifier unless it's a Function key / Insert / Home / End / PageUp / PageDown
        var isFunctionOrNav = (vk >= 0x70 && vk <= 0x7B) || vk is 0x2D or 0x24 or 0x23 or 0x21 or 0x22;
        if (modifiers == HotkeyModifiers.None && !isFunctionOrNav)
            return false;

        var tokens = new List<string>();
        if (modifiers.HasFlag(HotkeyModifiers.Control)) tokens.Add("Ctrl");
        if (modifiers.HasFlag(HotkeyModifiers.Alt)) tokens.Add("Alt");
        if (modifiers.HasFlag(HotkeyModifiers.Shift)) tokens.Add("Shift");
        if (modifiers.HasFlag(HotkeyModifiers.Win)) tokens.Add("Win");
        tokens.Add(keyDisplay);

        parsed = new ParsedHotkey(modifiers, vk, string.Join("+", tokens));
        return true;
    }
}
