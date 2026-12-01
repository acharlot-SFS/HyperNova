using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Nova.Core.Intents;
using Nova.Engine.Reasoning;
using Nova.Engine.Speech;
using Nova.Engine.Windows;

namespace Nova.Cli;

/// <summary>Tries the picture chooser. Nothing is ever pressed.</summary>
internal static class Looking
{
    public static int Run(string[] args)
    {
        using var gemma = new LocalReasoner(() => ModelPack.ReasonerLarge);
        if (!gemma.CanSee)
        {
            Console.WriteLine("Needs Gemma and its image part: models install reasoner-gemma4-e4b-images");
            return 1;
        }

        if (args is ["--window", var process, ..])
        {
            var window = Process.GetProcessesByName(process).Select(p => p.MainWindowHandle).FirstOrDefault(h => h != 0);
            var elements = window == 0 ? [] : ScreenElements.Pressable(window).Take(80).ToList();
            var picture = elements.Count == 0 ? null : WindowPicture.Numbered(window, [.. elements.Select(e => e.Bounds)]);
            if (picture is null)
            {
                Console.WriteLine("No window of that program could be pictured.");
                return 1;
            }

            if (Environment.GetEnvironmentVariable("NOVA_PICTURE") is { Length: > 0 } path) File.WriteAllBytes(path, picture);
            Console.WriteLine($"{elements.Count} marks");
            foreach (var request in args[2..])
                Ask(gemma, png: picture, request, $"{process}", [.. elements.Select(e => e.Name.Trim())], null);
            return 0;
        }

        // A post with icon buttons that have no names, so only looking can tell them apart.
        var (post, marks) = Post();
        var png = WindowPicture.Draw(post, marks, 0, 0);
        if (Environment.GetEnvironmentVariable("NOVA_PICTURE") is { Length: > 0 } file) File.WriteAllBytes(file, png);
        string[] none = [.. marks.Select(_ => "")];
        if (Environment.GetEnvironmentVariable("NOVA_NAMED") == "1") none = ["Like", "Comment", "Share", "Save", "Delete post"];
        // Said the way people talk, without naming the buttons. Written before first being run.
        (string Request, string Wanted)[] asks =
        [
            ("like this post", "press 1"),
            ("that's great news, let her know I enjoyed it", "press 1"),
            ("I want to say congratulations", "press 2"),
            ("my team should see this", "press 3"),
            ("I'll want to find this again later", "press 4"),
            ("I never want to see this again", "press 5"),
            ("it's way too loud in here", "volume_down"),
            ("I'm finished with this tab", "close_tab"),
            ("take me further down the page", "scroll_down"),
            ("bring up the calculator", "open calculator"),
            ("tell me a joke", "none"),
            ("what a lovely day it is", "none"),
        ];
        if (args is ["--file", var tsv])
        {
            asks = [.. File.ReadAllLines(tsv).Where(l => l.Length > 0 && !l.StartsWith('#'))
                .Select(l => l.Split('\t')).Select(p => (p[0], p[1]))];
        }

        var right = asks.Count(a => Ask(gemma, png, a.Request, "Chrome (Feed)", none, a.Wanted));
        Console.WriteLine($"{right} of {asks.Length} as wanted");
        return 0;
    }

    private static bool Ask(IImageChooser eyes, byte[] png, string request, string app, string[] labels, string? wanted)
    {
        var timer = Stopwatch.StartNew();
        var reply = eyes.Decide(png, request, app, labels, TimeSpan.FromMinutes(2)) ?? "(no answer)";
        var ok = wanted?.Split('|').Contains(reply) == true;
        var shown = SeeingPrompt.Pressed(reply, labels.Length) is { } i ? $"{reply} {labels[i]}" : reply;
        Console.WriteLine($"{(ok ? "PASS" : "----")}  {request} → {shown} ({timer.ElapsedMilliseconds} ms)");
        return ok;
    }

    private static (BitmapSource, List<Rect>) Post() => StaThread.Run(() =>
    {
        var visual = new DrawingVisual();
        var marks = new List<Rect>();
        using (var drawing = visual.RenderOpen())
        {
            var face = new Typeface("Segoe UI");
            void Text(string words, double x, double y, double size) => drawing.DrawText(new FormattedText(words,
                System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, face, size, Brushes.Black, 1),
                new Point(x, y));
            drawing.DrawRectangle(Brushes.WhiteSmoke, null, new Rect(0, 0, 900, 600));
            drawing.DrawRoundedRectangle(Brushes.White, new Pen(Brushes.Gainsboro, 1), new Rect(100, 60, 700, 440), 12, 12);
            drawing.DrawEllipse(Brushes.SteelBlue, null, new Point(150, 110), 24, 24);
            Text("Maya Chen", 190, 90, 20);
            Text("We finally shipped it! Thanks to everyone who helped.", 125, 155, 22);
            drawing.DrawRectangle(Brushes.LightSteelBlue, null, new Rect(125, 200, 650, 200));
            string[] icons = ["\uE8E1", "\uE90A", "\uE72D", "\uE734", "\uE74D"]; // thumb, comment, share, star, bin
            var symbols = new Typeface("Segoe MDL2 Assets");
            for (var i = 0; i < icons.Length; i++)
            {
                var x = 140 + i * 130;
                drawing.DrawText(new FormattedText(icons[i], System.Globalization.CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight, symbols, 34, Brushes.DimGray, 1), new Point(x, 440));
                marks.Add(new Rect(x - 8, 432, 52, 50));
            }
        }

        var bitmap = new RenderTargetBitmap(900, 600, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();
        return ((BitmapSource)bitmap, marks);
    });
}
