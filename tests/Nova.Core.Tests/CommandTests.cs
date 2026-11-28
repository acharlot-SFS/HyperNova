using Nova.Core.Commands;

namespace Nova.Core.Tests;

public class CommandTests
{
    private static string Parse(string phrase, bool remote = false)
    {
        return CommandParser.TryParse(phrase, new ParserOptions { RemoteEnabled = remote }, out var actions)
            ? string.Join(" | ", actions.Select(Show))
            : "?";
    }

    private static string Show(VoiceAction action) => action switch
    {
        PressKeys k => "keys " + k.Chord + (k.Times > 1 ? " x" + k.Times : ""),
        OpenApp a => "app " + a.Name,
        OpenUrl u => "url " + u.Url + (u.Browser is null ? "" : " in " + u.Browser),
        TypeText t => "type " + t.Heard,
        Volume v => "volume " + v.Change + (v.Change == VolumeChange.Set ? " " + v.Level : ""),
        ClickByName c => "click " + c.Name,
        ClickByPosition p => $"position {p.Position} {p.Kind}",
        SwitchBrowserTab t => "tab " + t.Title,
        SearchSite s => "search " + s.Query,
        Send => "send",
        RunSystem s => "system " + s.Command,
        Media m => "media " + m.Command,
        ControlWindow w => "window " + w.Command,
        Scroll s => "scroll " + s.Direction,
        _ => action.GetType().Name,
    };

    // Every phrase on Infina's public voice-command list.
    [Theory]
    [InlineData("Send.", "send")]
    [InlineData("submit", "send")]
    [InlineData("press enter", "send")]
    [InlineData("new line", "keys Shift+Enter")]
    [InlineData("new paragraph", "keys Shift+Enter x2")]
    [InlineData("press escape", "keys Escape")]
    [InlineData("press tab", "keys Tab")]
    [InlineData("next field", "keys Tab")]
    [InlineData("press command c", "keys Ctrl+C")]
    [InlineData("press control shift t", "keys Ctrl+Shift+T")]
    [InlineData("press option f4", "keys Alt+F4")]
    [InlineData("select all", "keys Ctrl+A")]
    [InlineData("select the line", "keys Home | keys Shift+End")]
    [InlineData("select the last word", "keys Ctrl+Shift+Left")]
    [InlineData("delete the last word", "keys Ctrl+Backspace")]
    [InlineData("delete the last three words", "keys Ctrl+Backspace x3")]
    [InlineData("delete the line", "keys Home | keys Shift+End | keys Backspace")]
    [InlineData("start over", "ScratchLast")]
    [InlineData("start a meeting", "url https://meet.google.com/new")]
    [InlineData("new tab", "keys Ctrl+T")]
    [InlineData("close tab", "keys Ctrl+W")]
    [InlineData("Closed tab.", "keys Ctrl+W")]
    [InlineData("next tab", "keys Ctrl+Tab")]
    [InlineData("previous tab", "keys Ctrl+Shift+Tab")]
    [InlineData("reload", "keys F5")]
    [InlineData("refresh", "keys F5")]
    [InlineData("minimize this", "window Minimize")]
    [InlineData("close this", "window Close")]
    [InlineData("quit this", "window Quit")]
    [InlineData("show desktop", "system ShowDesktop")]
    [InlineData("volume up", "volume Up")]
    [InlineData("volume down", "volume Down")]
    [InlineData("volume 50", "volume Set 50")]
    [InlineData("volume fifty percent", "volume Set 50")]
    [InlineData("set the volume to 30%", "volume Set 30")]
    [InlineData("mute", "volume Mute")]
    [InlineData("unmute", "volume Unmute")]
    [InlineData("lock screen", "system Lock")]
    [InlineData("dark mode", "system DarkMode")]
    [InlineData("light mode", "system LightMode")]
    [InlineData("take a screenshot", "system Screenshot")]
    [InlineData("empty trash", "system EmptyTrash")]
    [InlineData("next song", "media NextTrack")]
    [InlineData("previous song", "media PreviousTrack")]
    [InlineData("pause the music", "media Pause")]
    [InlineData("play music", "media Play")]
    // Mac-only in Infina; supported here on Windows.
    [InlineData("open youtube.com", "url https://youtube.com")]
    [InlineData("open youtube dot com", "url https://youtube.com")]
    [InlineData("open Chrome and go to x.com", "url https://x.com in chrome")]
    [InlineData("click in the text box", "FocusTextBox")]
    [InlineData("new Terminal tab", "RunApp")]
    [InlineData("new chat", "click new chat")]
    [InlineData("next chat", "keys Alt+Down")]
    [InlineData("switch windows", "keys Alt+Tab")]
    [InlineData("next desktop", "keys Ctrl+Win+Right")]
    [InlineData("scroll down", "scroll Down")]
    [InlineData("scroll to the top", "scroll Top")]
    [InlineData("go back", "keys Alt+Left")]
    [InlineData("go forward", "keys Alt+Right")]
    [InlineData("click Sign in", "click sign in")]
    [InlineData("open the first result", "position 1 result")]
    [InlineData("second one", "position 2 one")]
    [InlineData("can you open the second email", "position 2 email")]
    [InlineData("search invoices", "search invoices")]
    [InlineData("go to the Figma tab", "tab figma")]
    // Said your own way, or two things at once
    [InlineData("could you please take a screenshot", "system Screenshot")]
    [InlineData("new tab and then reload", "keys Ctrl+T | keys F5")]
    [InlineData("open Slack and type thanks Maya", "app slack | type thanks maya")]
    [InlineData("open Wikipedia and search for black holes", "url https://en.wikipedia.org/w/index.php?search=black%20holes")]
    [InlineData("open Slack", "app slack")]
    public void UnderstandsCommands(string phrase, string expected) => Assert.Equal(expected, Parse(phrase));

    // Asking for another tab, or a neighbouring one, is not naming a tab.
    [Theory]
    [InlineData("open another tab for me", "keys Ctrl+T")]
    [InlineData("open another tab", "keys Ctrl+T")]
    [InlineData("open one more tab", "keys Ctrl+T")]
    [InlineData("open a tab", "keys Ctrl+T")]
    [InlineData("another tab", "keys Ctrl+T")]
    [InlineData("go to the next tab", "keys Ctrl+Tab")]
    [InlineData("switch to the previous tab", "keys Ctrl+Shift+Tab")]
    [InlineData("go to the second tab", "position 2 tab")]
    [InlineData("open up the figma tab", "tab figma")]
    [InlineData("open the other tab", "?")]
    // "open up" is one verb.
    [InlineData("open up my inbox", "app inbox")]
    [InlineData("open up spotify", "app spotify")]
    [InlineData("start up notepad", "app notepad")]
    [InlineData("open Upwork", "app upwork")]
    // Common ways of asking that should not depend on the language model.
    [InlineData("skip this one", "media NextTrack")]
    [InlineData("kill the sound", "volume Mute")]
    [InlineData("turn the audio off for a moment", "volume Mute")]
    [InlineData("kill the sound for a sec please", "volume Mute")]
    [InlineData("skip", "?")]
    // Words to be typed keep their endings.
    [InlineData("new tab and type see you for now", "keys Ctrl+T | type see you for now")]
    public void HandlesReportedPhrasings(string phrase, string expected) => Assert.Equal(expected, Parse(phrase));

    [Theory]
    [InlineData("inbox", true)]
    [InlineData("email", true)]
    [InlineData("e-mail", true)]
    [InlineData("gmail", false)]
    [InlineData("outlook", false)]
    [InlineData("mailchimp", false)]
    public void KnowsWhenMailIsMeant(string name, bool mail) => Assert.Equal(mail, Mail.Means(name));

    [Fact]
    public void PrefersAnInstalledMailProgram()
    {
        Assert.Equal("Outlook", Mail.PreferredApp(["Notepad", "Thunderbird", "Outlook"]));
        Assert.Equal("Thunderbird", Mail.PreferredApp(["Notepad", "Thunderbird"]));
        Assert.Null(Mail.PreferredApp(["Notepad", "Outlook Express Archive Viewer"]));
    }

    [Theory]
    [InlineData("next")]
    [InlineData("back")]
    [InlineData("what is the weather like today")]
    [InlineData("book me a flight to Paris")]
    public void RefusesWhatItDoesNotKnow(string phrase) => Assert.Equal("?", Parse(phrase));

    [Theory]
    [InlineData("Reply", "click reply")]
    [InlineData("Not now", "click not now")]
    [InlineData("Fix my resume", "click fix my resume")]
    public void RemotePressesWhatYouName(string phrase, string expected) =>
        Assert.Equal(expected, Parse(phrase, remote: true));

    [Theory]
    [InlineData("Send", true)]
    [InlineData("Delete message", true)]
    [InlineData("Pay now", true)]
    [InlineData("Sign out", true)]
    [InlineData("Buy it now", true)]
    [InlineData("Reply", false)]
    [InlineData("Compose", false)]
    [InlineData("Sender details", false)]
    public void KnowsWhichButtonsAreRisky(string name, bool risky) =>
        Assert.Equal(risky, SensitiveNames.NeedsConfirmation(name));
}
