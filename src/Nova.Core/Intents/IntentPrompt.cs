using System.Text;

namespace Nova.Core.Intents;

/// <summary>
/// The instructions for the on-device model, written in ChatML (see <see cref="Chat"/>). Everything up to
/// the request itself is identical every time, so the model only has to read it once.
/// </summary>
public static class IntentPrompt
{
    // These examples must not repeat requests in tools/Nova.Cli/eval, or the measurement is meaningless.
    private static readonly (string Request, string Reply)[] Examples =
    [
        ("this is deafening", "volume_down"),
        ("everything's far too faint", "volume_up"),
        ("no audio at all please", "mute"),
        ("volume at three quarters please", "set_volume 75"),
        ("what's the weather like", "none"),
        ("this track is boring, another one", "next_song"),
        ("I need my notes app", "open notepad"),
        ("that tab's no use to me anymore", "close_tab"),
        ("find directions to the airport", "search directions to the airport"),
        ("can you reschedule my dentist appointment", "none"),
        ("scribble down running late sorry", "type running late sorry"),
        ("press the thing that says subscribe", "click subscribe"),
        ("show me the third video", "pick 3 video"),
        ("keep what I've done and then shut this", "save ; close_window"),
        ("make the wifi signal stronger", "none"),
        ("message Alex that I'm on my way", "none"),
        ("buy me some running shoes", "none"),
        ("I love this song", "none"),
        ("hop over to my news tab", "switch_tab news"),
        ("tidy up my grammar here", "none"),
        ("it's far too bright in this app, go dim", "dark_mode"),
    ];

    /// <summary>The unchanging part of the conversation.</summary>
    public static string Prefix { get; } = BuildPrefix();

    /// <summary>The part that differs for each request.</summary>
    public static string Suffix(string request) =>
        // Strip anything that could pass for the chat markers.
        $"<|im_start|>user\n{request.Replace("<", " ").Replace(">", " ").Replace('\n', ' ').Trim()}<|im_end|>\n<|im_start|>assistant\n";

    private static string BuildPrefix()
    {
        var system = new StringBuilder();
        system.Append("You control a Windows computer. The user says what they want in their own words. ");
        system.Append("Reply with the matching command only. Join several commands with \" ; \".\n");
        system.Append("Reply none when the user is chatting, asking a question, asking for something no command does, ");
        system.Append("or telling you not to do something. You cannot book, buy, email or message anyone, ");
        system.Append("or change settings that have no command, such as brightness, wifi or bluetooth. ");
        system.Append("When unsure, reply none.\n\nCommands:\n");
        foreach (var (name, meaning) in IntentCode.Simple) system.Append($"{name}: {meaning}\n");
        foreach (var (name, argument, meaning) in IntentCode.WithArgument) system.Append($"{name} <{argument}>: {meaning}\n");

        var prompt = new StringBuilder($"<|im_start|>system\n{system}<|im_end|>\n");
        foreach (var (request, reply) in Examples)
            prompt.Append($"<|im_start|>user\n{request}<|im_end|>\n<|im_start|>assistant\n{reply}<|im_end|>\n");
        return prompt.ToString();
    }
}
