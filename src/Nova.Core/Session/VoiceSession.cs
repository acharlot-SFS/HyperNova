using System.Text.RegularExpressions;
using Nova.Core.Commands;

namespace Nova.Core.Session;

/// <summary>A word that hands the request after it to one particular language model.</summary>
public sealed record ModelKeyword(string Word, string Model);

public sealed class SessionOptions
{
    public IReadOnlyList<ModelKeyword> Keywords { get; init; } = [];

    /// <summary>Said to switch from typing to commands.</summary>
    public string CommandWord { get; init; } = "Nova";

    /// <summary>Said on its own to switch back to typing.</summary>
    public string TypingWord { get; init; } = "scribe";

    /// <summary>How long after a bare "type" the next sentence is still typed.</summary>
    public TimeSpan TypeWindow { get; init; } = TimeSpan.FromSeconds(20);

    /// <summary>The user's own phrases. They come before the built-in commands.</summary>
    public IReadOnlyList<CustomCommand> Custom { get; init; } = [];

    public bool RemoteEnabled { get; init; }
    public bool ConfirmDestructive { get; init; } = true;
    public TimeSpan ConfirmationWindow { get; init; } = TimeSpan.FromSeconds(12);

    /// <summary>Hand requests that are not exact commands to the on-device model.</summary>
    public bool Interpret { get; init; }
}

public enum OutcomeKind
{
    /// <summary>Nothing to do.</summary>
    Ignored,

    /// <summary>Carry out <see cref="Outcome.Actions"/>.</summary>
    Run,

    /// <summary>The switching word was said, so this is typing mode again.</summary>
    BackToTyping,

    /// <summary>"Type" was said on its own: the next sentence is to be typed.</summary>
    AwaitingText,

    /// <summary>Waiting for a "yes" before running <see cref="Outcome.Actions"/>.</summary>
    AskToConfirm,

    Cancelled,

    /// <summary>Not understood. Never typed into an app.</summary>
    NotUnderstood,

    /// <summary>
    /// Not an exact command; <see cref="Outcome.Phrase"/> needs interpreting.
    /// <see cref="Outcome.Actions"/> holds a fallback guess, possibly empty.
    /// </summary>
    NeedsInterpretation,

    /// <summary>"It" or "that again" with nothing to refer to; <see cref="Outcome.Message"/> says so.</summary>
    Unclear,

    /// <summary>A model's keyword was said on its own: <see cref="Outcome.Model"/> stays on.</summary>
    ModelOn,

    /// <summary>The word for Nova Mode was said on its own: the model a keyword switched on is let go.</summary>
    ModelOff,

    /// <summary><see cref="Outcome.Phrase"/> says what on screen to press.</summary>
    OnScreen,

    /// <summary>"On the screen" was said on its own: the next sentence says what to press.</summary>
    AwaitingScreen,

    /// <summary><see cref="Outcome.Phrase"/> is for the model <see cref="Outcome.Model"/> to work out.</summary>
    Delegate,
}

public sealed record Outcome(OutcomeKind Kind, IReadOnlyList<VoiceAction> Actions, string Message = "")
{
    /// <summary>The words that were said.</summary>
    public string? Phrase { get; init; }

    /// <summary>The language model a keyword asked for.</summary>
    public string? Model { get; init; }

    public static readonly Outcome Ignored = new(OutcomeKind.Ignored, []);
}

/// <summary>
/// Remembers whether what is said gets typed or obeyed, and reads what is said in Nova Mode.
/// In typing mode the only thing it listens for is the word that switches over.
/// </summary>
public sealed partial class VoiceSession(Func<SessionOptions> options, TimeProvider? clock = null)
{
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private readonly Lock _gate = new();
    private volatile bool _commandMode;
    private readonly FollowUps _recent = new(clock ?? TimeProvider.System);

    /// <summary>What was last acted on, for "close it" and the like.</summary>
    public FollowUps Recent => _recent;

    // A question waiting for "yes" or "no".
    private List<VoiceAction> _pending = [];
    private DateTimeOffset _askedAt;

    // When a bare "type" was said, while its sentence is still awaited.
    private DateTimeOffset? _typeSaid;

    // When "on the screen" was said on its own, and for which model, while the rest is awaited.
    private (string? Model, DateTimeOffset At)? _screenSaid;

    // The model switched on by its keyword said alone, until released.
    private volatile string? _activeModel;

    public bool CommandMode => _commandMode;

    /// <summary>
    /// The model switched on by saying its keyword alone: it works out whatever is not an exact
    /// command, until <see cref="ReleaseModel"/> or leaving Nova Mode.
    /// </summary>
    public string? ActiveModel => _activeModel;

    /// <summary>Goes back to how things were before a keyword switched a model on.</summary>
    public void ReleaseModel() => _activeModel = null;

    public bool Asking
    {
        get
        {
            lock (_gate) return _pending.Count > 0 && _clock.GetUtcNow() <= _askedAt + options().ConfirmationWindow;
        }
    }

    /// <summary>True after a bare "type", while the words to be typed are awaited.</summary>
    public bool AwaitingText
    {
        get
        {
            lock (_gate) return _typeSaid is { } said && _clock.GetUtcNow() <= said + options().TypeWindow;
        }
    }

    public void SetCommandMode(bool on)
    {
        lock (_gate)
        {
            _commandMode = on;
            _pending = [];
            _typeSaid = null;
            _screenSaid = null;
            _activeModel = null;
        }

        _recent.Forget();
    }

    /// <summary>Drops any question or sentence still being waited for.</summary>
    public void Forget()
    {
        lock (_gate)
        {
            _pending = [];
            _typeSaid = null;
            _screenSaid = null;
            _activeModel = null;
        }

        _recent.Forget();
    }

    /// <summary>Asks for a "yes" before <paramref name="actions"/> run.</summary>
    public void AskToConfirm(IEnumerable<VoiceAction> actions)
    {
        lock (_gate)
        {
            _pending = [.. actions];
            _askedAt = _clock.GetUtcNow();
        }
    }

    /// <summary>
    /// True if the word that switches to commands was said, and nothing else. A sentence that
    /// merely begins with it is not a switch.
    /// </summary>
    public bool IsCommandWord(string transcript) =>
        StripCommandWord(LeadingNoise().Replace(transcript.Trim(), ""), out var rest) &&
        CommandParser.Normalize(rest).Length == 0;

    // True if the utterance begins with the command word; `rest` is what follows it.
    private bool StripCommandWord(string text, out string rest)
    {
        return StripWord(text, options().CommandWord, out rest);
    }

    // True if the text begins with `spoken`; `rest` is what follows it.
    private static bool StripWord(string text, string spoken, out string rest)
    {
        rest = "";
        var word = CommandParser.Normalize(spoken);
        if (word.Length == 0) return false;

        // The recogniser does not always spell Nova's name the same way.
        var pattern = word == "nova"
            ? @"(?:novah?|no[\s,-]+va)"
            : string.Join(@"[\s,-]*", word.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(Regex.Escape));
        var match = Regex.Match(text, $@"^\W*{pattern}(?![\p{{L}}\p{{N}}'’])[\s,.:;!?-]*", RegexOptions.IgnoreCase);
        if (!match.Success) return false;
        rest = text[match.Length..];
        return true;
    }

    // Said on its own, so a request that merely contains the word does not switch.
    private static bool IsTypingWord(string said, SessionOptions o)
    {
        var word = CommandParser.Normalize(o.TypingWord);
        // "Scribe" on its own is often heard as "describe".
        return said == word || (word == "scribe" && said is "describe" or "scribed" or "scribes");
    }

    /// <summary>True if nothing was said but "um" and the like.</summary>
    public static bool IsOnlyNoise(string transcript) =>
        CommandParser.Normalize(LeadingNoise().Replace(transcript.Trim() + " ", "")).Length == 0;

    /// <summary>
    /// Reads one utterance said in Nova Mode. <paramref name="startedAt"/> is when the speaker
    /// began, so a "yes" said before the question was asked is not taken as its answer.
    /// </summary>
    public Outcome Command(string transcript, DateTimeOffset? startedAt = null, Func<Front>? front = null)
    {
        lock (_gate)
        {
            var o = options();
            var when = startedAt ?? _clock.GetUtcNow();
            if (when > _askedAt + o.ConfirmationWindow) _pending = [];
            if (_typeSaid is { } said && when > said + o.TypeWindow) _typeSaid = null;
            if (_screenSaid is { } asked && when > asked.At + o.TypeWindow) _screenSaid = null;

            var whole = LeadingNoise().Replace(transcript.Trim(), "");
            // The switch back happens only for its word alone.
            if (IsTypingWord(CommandParser.Normalize(whole), o)) return BackToTyping();

            // Already in Nova Mode, saying its word first ("Nova, reload") is harmless.
            var named = StripCommandWord(whole, out var after);
            var text = named ? after : whole;
            var normalized = CommandParser.Normalize(text);
            if (normalized.Length == 0)
            {
                // Its word alone goes back to plain Nova, away from a model switched on by keyword.
                if (!named || _activeModel is null) return Outcome.Ignored;
                _activeModel = null;
                return new Outcome(OutcomeKind.ModelOff, []);
            }

            // After a bare "type", whatever comes next is words, not a command.
            if (_typeSaid is not null)
            {
                _typeSaid = null;
                return Abandon().IsMatch(CommandParser.Normalize(whole))
                    ? new Outcome(OutcomeKind.Cancelled, [], "Cancelled")
                    : new Outcome(OutcomeKind.Run, DictationActions(whole));
            }

            // After "on the screen" on its own, whatever comes next says what to press.
            if (_screenSaid is { } waiting)
            {
                _screenSaid = null;
                return Abandon().IsMatch(normalized)
                    ? new Outcome(OutcomeKind.Cancelled, [], "Cancelled")
                    : OnScreen(text, waiting.Model, when);
            }

            if (_pending.Count > 0)
            {
                if (Yes().IsMatch(normalized))
                {
                    // Commands queue up while the button is held: one said before the question is no answer to it.
                    if (when < _askedAt) return Outcome.Ignored;
                    var actions = _pending;
                    _pending = [];
                    return new Outcome(OutcomeKind.Run, actions, "Confirmed");
                }

                _pending = [];
                if (No().IsMatch(normalized)) return new Outcome(OutcomeKind.Cancelled, [], "Cancelled");
                // Something else was asked for instead.
            }

            if (_activeModel is not null && Abandon().IsMatch(normalized))
            {
                _activeModel = null;
                return new Outcome(OutcomeKind.Cancelled, [], "Cancelled");
            }

            // The longest first, so "gemma big" is not read as "gemma" asking for "big".
            foreach (var keyword in o.Keywords.OrderByDescending(k => k.Word.Length))
            {
                if (!StripWord(text, keyword.Word, out var request)) continue;
                if (ScreenWords().Match(request) is { Success: true } pointed)
                    return OnScreen(request[pointed.Length..], keyword.Model, when);
                if (CommandParser.Normalize(request).Length > 0)
                    return new Outcome(OutcomeKind.Delegate, []) { Phrase = request.Trim(), Model = keyword.Model };
                _activeModel = keyword.Model;
                return new Outcome(OutcomeKind.ModelOn, []) { Model = keyword.Model };
            }

            // "On the screen, …" is about what can be seen, and nothing else is.
            if (ScreenWords().Match(text) is { Success: true } screen)
                return OnScreen(text[screen.Length..], _activeModel, when);

            if (CustomCommands.Find(o.Custom, text) is { } custom)
            {
                return CustomCommands.TryResolve(custom, out var own, out _)
                    ? Run(own, o) with { Phrase = text }
                    : new Outcome(OutcomeKind.NotUnderstood, [], custom.Phrase);
            }

            if (_recent.Read(normalized, front ?? (static () => new Front(0, "this window"))) is { } followUp)
            {
                if (followUp.Actions.Count == 0)
                    return new Outcome(OutcomeKind.Unclear, [], $"Not sure what “{text.Trim().TrimEnd('.', '!', '?')}” refers to");
                if (followUp.Question is { } question && o.ConfirmDestructive)
                {
                    _pending = [.. followUp.Actions];
                    _askedAt = _clock.GetUtcNow();
                    return new Outcome(OutcomeKind.AskToConfirm, followUp.Actions, question + " Say “yes” or “no”.");
                }

                return Run([.. followUp.Actions], o) with { Phrase = text };
            }

            var type = TypePrefix().Match(text);
            if (type.Success)
            {
                var body = text[type.Length..].Trim();
                if (body.Length > 0) return new Outcome(OutcomeKind.Run, DictationActions(body));
                _typeSaid = when;
                return new Outcome(OutcomeKind.AwaitingText, []);
            }

            if (SendOnly().IsMatch(normalized)) return Run([new Send()], o);
            if (TryOpenThen(text, out var opening)) return Run(opening, o) with { Phrase = text };

            return Read(text, o);
        }
    }

    // `rest` is what followed "on the screen".
    private Outcome OnScreen(string rest, string? model, DateTimeOffset when)
    {
        var target = ClickVerb().Replace(rest.Trim(), "").Trim().TrimEnd('.', '!', '?', ',');
        if (CommandParser.Normalize(target).Length > 0)
            return new Outcome(OutcomeKind.OnScreen, []) { Phrase = target, Model = model };
        _screenSaid = (model, when);
        return new Outcome(OutcomeKind.AwaitingScreen, []);
    }

    [GeneratedRegex(@"^\W*on[\s-]*(?:(?:the|my|this)\s+)?screen(?![\p{L}])[\s,.:;!?-]*", RegexOptions.IgnoreCase)]
    private static partial Regex ScreenWords();

    [GeneratedRegex(@"^(?:please\s+)?(?:click|press|tap|select|choose)(?![\p{L}])(?:\s+on(?![\p{L}]))?[\s,.:]*", RegexOptions.IgnoreCase)]
    private static partial Regex ClickVerb();

    private Outcome BackToTyping()
    {
        _commandMode = false;
        _pending = [];
        _typeSaid = null;
        _screenSaid = null;
        _activeModel = null;
        _recent.Forget();
        return new Outcome(OutcomeKind.BackToTyping, []);
    }

    private Outcome Read(string command, SessionOptions o)
    {
        var phrase = command.Trim();
        var parserOptions = new ParserOptions { RemoteEnabled = o.RemoteEnabled };
        var understood = CommandParser.TryParse(command, parserOptions, out var actions);
        var guessed = understood && actions is [ClickByName { Guessed: true }];

        // A long ramble is not a command, and reading it would take the model too long.
        var active = _activeModel;
        if ((o.Interpret || active is not null) && (!understood || guessed) && phrase.Split(' ').Length <= 30)
            return new Outcome(OutcomeKind.NeedsInterpretation, guessed ? actions : []) { Phrase = phrase, Model = active };

        return understood
            ? Run(actions, o) with { Phrase = phrase }
            : new Outcome(OutcomeKind.NotUnderstood, [], phrase.TrimEnd('.', '!', '?'));
    }

    // "Open Slack. Type thanks, Maya. Send it." keeps the capitals of what is to be typed.
    private static bool TryOpenThen(string text, out List<VoiceAction> actions)
    {
        actions = [];
        if (!OpenPrefix().IsMatch(text)) return false;

        var sentence = text;
        string? dictated = null;
        var split = ThenType().Match(sentence);
        if (split.Success)
        {
            dictated = split.Groups["body"].Value.Trim();
            sentence = sentence[..split.Index];
        }

        var send = TrailingSend().Match(sentence);
        if (send.Success) sentence = sentence[..(send.Groups["end"].Index + 1)];
        if (!split.Success && !send.Success) return false;

        if (!CommandParser.TryParse(sentence, new ParserOptions(), out var parsed) || parsed[0] is not (OpenApp or OpenUrl))
            return false;

        actions.AddRange(parsed);
        if (dictated is not null) actions.AddRange(DictationActions(dictated));
        if (send.Success) actions.Add(new Send());
        return true;
    }

    // "type fix the tests. Send it." types, then sends. The pause (a full stop) is required,
    // so "type remind me to send it" is typed in full.
    private static List<VoiceAction> DictationActions(string body)
    {
        var send = TrailingSend().Match(body);
        if (!send.Success) return [new TypeText(body)];
        var kept = body[..(send.Groups["end"].Index + 1)].TrimEnd(',', ';');
        return [new TypeText(kept), new Send()];
    }

    private Outcome Run(List<VoiceAction> actions, SessionOptions o)
    {
        if (o.ConfirmDestructive && actions.FirstOrDefault(a => a.ConfirmationPrompt is not null) is { } risky)
        {
            _pending = actions;
            _askedAt = _clock.GetUtcNow();
            return new Outcome(OutcomeKind.AskToConfirm, actions, risky.ConfirmationPrompt + " Say “yes” or “no”.");
        }

        return new Outcome(OutcomeKind.Run, actions);
    }

    [GeneratedRegex(@"^(?:(?:um+|uh+|hmm+)(?:[\s,.]+|$))+", RegexOptions.IgnoreCase)]
    private static partial Regex LeadingNoise();

    // "type" needs to be the first word; "typed", "typing" and "prototype" do not count.
    [GeneratedRegex(@"^\W*type(?![\p{L}\p{N}'-])[\s,.:;!?-]*", RegexOptions.IgnoreCase)]
    private static partial Regex TypePrefix();

    [GeneratedRegex(@"^(?:cancel|cancel that|never mind|nevermind)$")]
    private static partial Regex Abandon();

    [GeneratedRegex(@"^\W*open(?![\p{L}\p{N}'])", RegexOptions.IgnoreCase)]
    private static partial Regex OpenPrefix();

    [GeneratedRegex(@"(?:[.!?,]\s*|\s+and\s+(?:then\s+)?)type(?![\p{L}])[\s,:]*(?<body>.+)$", RegexOptions.IgnoreCase)]
    private static partial Regex ThenType();

    [GeneratedRegex(@"(?<end>[.!?])\s*(?:and\s+)?(?:send it|send that)[\s.!]*$", RegexOptions.IgnoreCase)]
    private static partial Regex TrailingSend();

    [GeneratedRegex(@"^(?:send it|send that|enter|press enter)(?: (?:send it|enter))*$")]
    private static partial Regex SendOnly();

    [GeneratedRegex(@"^(?:yes|yeah|yep|yup|yes please|yes do it|confirm|confirmed|do it|go ahead|sure)$")]
    private static partial Regex Yes();

    [GeneratedRegex(@"^(?:no|nope|no thanks|cancel|cancel that|stop|never mind|nevermind|don't|do not)$")]
    private static partial Regex No();
}
