using System.Text.RegularExpressions;

namespace Nova.Core.Commands;

/// <summary>Buttons that are never pressed without a spoken "yes".</summary>
public static partial class SensitiveNames
{
    public static bool NeedsConfirmation(string buttonName) => Risky().IsMatch(buttonName);

    [GeneratedRegex(@"\b(send|post|publish|delete|remove|pay|buy|purchase|order|checkout|check out|sign out|log out|logout|signout|transfer|unsubscribe|discard|erase|empty|format|uninstall|reset|deactivate|submit|confirm|merge|deploy)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Risky();
}
