using System.Text;

namespace Nova.Core.Text.Cleanup;

/// <summary>Writes spoken shell commands the way you would type them.</summary>
internal static class TerminalFormatter
{
    private static readonly HashSet<string> KnownCommands =
    [
        "git", "npm", "npx", "yarn", "pnpm", "cd", "ls", "dir", "dotnet", "python", "pip", "node",
        "docker", "kubectl", "cargo", "go", "make", "ssh", "scp", "curl", "cat", "echo", "mkdir",
        "rm", "cp", "mv", "grep", "find", "code", "claude", "gh", "winget", "choco", "sudo",
    ];

    public static string Format(string spoken)
    {
        var tokens = Token.Tokenize(spoken);
        Disfluencies.RemoveFillers(tokens);
        var words = tokens.Where(t => !t.IsBreak).Select(t => t.Word).ToList();

        // Only a leading command name tells us this is a command and not a prompt to an AI tool.
        if (words.Count == 0 || !KnownCommands.Contains(words[0].ToLowerInvariant()))
            return "";

        var sb = new StringBuilder();
        var glueNext = false;
        for (var i = 0; i < words.Count; i++)
        {
            var w = words[i].ToLowerInvariant();
            var next = i + 1 < words.Count ? words[i + 1].ToLowerInvariant() : "";
            string? symbol = null;
            var glueLeft = false;
            var glueRight = false;
            var consumed = 1;

            switch (w)
            {
                case "dash" or "hyphen" when next is "dash" or "hyphen":
                    symbol = "--";
                    glueRight = true;
                    consumed = 2;
                    break;
                case "dash" or "hyphen":
                    symbol = "-";
                    glueRight = true;
                    break;
                case "dot" when next == "slash":
                    symbol = "./";
                    glueRight = true;
                    consumed = 2;
                    break;
                case "dot" when next == "dot":
                    symbol = "..";
                    consumed = 2;
                    break;
                case "dot":
                    symbol = ".";
                    glueLeft = sb.Length > 0 && i + 1 < words.Count;
                    glueRight = glueLeft;
                    break;
                case "slash":
                    symbol = "/";
                    glueLeft = glueRight = true;
                    break;
                case "underscore":
                    symbol = "_";
                    glueLeft = glueRight = true;
                    break;
                case "pipe":
                    symbol = "|";
                    break;
                case "tilde":
                    symbol = "~";
                    glueRight = next == "slash";
                    break;
                case "star" or "asterisk":
                    symbol = "*";
                    break;
                case "quote" or "unquote":
                    var opening = sb.ToString().Count(c => c == '"') % 2 == 0;
                    symbol = "\"";
                    glueRight = opening;
                    glueLeft = !opening;
                    break;
                case "ampersand" when next == "ampersand":
                    symbol = "&&";
                    consumed = 2;
                    break;
                case "greater" when next == "than":
                    symbol = ">";
                    consumed = 2;
                    break;
            }

            var text = symbol ?? (i == 0 ? w : words[i]);
            if (sb.Length > 0 && !glueNext && !glueLeft) sb.Append(' ');
            sb.Append(text);
            glueNext = glueRight;
            i += consumed - 1;
        }

        return sb.ToString();
    }
}
