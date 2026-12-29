using System.Globalization;
using System.Text;

namespace PhoneWebcam.Core.Protocol;

/// <summary>Makes names from other devices safe to show.</summary>
internal static class ForeignText
{
    private const int MaxLength = 64;

    /// <summary>Removes control and invisible formatting characters and shortens the text to 64 characters.</summary>
    public static string Clean(string? text)
    {
        var clean = new StringBuilder(MaxLength);
        foreach (var rune in (text ?? "").EnumerateRunes())
        {
            if (clean.Length + rune.Utf16SequenceLength > MaxLength)
            {
                break;
            }

            if (IsVisible(rune))
            {
                clean.Append(rune.ToString());
            }
        }

        return clean.ToString().Trim();
    }

    // Formatting characters include those that reverse the writing direction and can disguise a name.
    private static bool IsVisible(Rune rune) => rune != Rune.ReplacementChar && Rune.GetUnicodeCategory(rune) is not (
        UnicodeCategory.Control or
        UnicodeCategory.Format or
        UnicodeCategory.LineSeparator or
        UnicodeCategory.ParagraphSeparator or
        UnicodeCategory.PrivateUse or
        UnicodeCategory.OtherNotAssigned);
}
