namespace Nova.Core.Intents;

/// <summary>How a language model expects a conversation to be written out.</summary>
public enum ChatFormat
{
    /// <summary>Qwen2.5's, which is what the prompts are written in.</summary>
    ChatML,

    /// <summary>Qwen3.5's: the same, but told not to think aloud before each reply.</summary>
    ChatMLWithoutThinking,

    /// <summary>Gemma 4's.</summary>
    Gemma,
}

public static class Chat
{
    /// <summary>Rewrites a prompt, or a piece of one, from ChatML into <paramref name="format"/>.</summary>
    public static string In(ChatFormat format, string chatml) => format switch
    {
        // An empty thought where a reply is due is how thinking is switched off.
        ChatFormat.ChatMLWithoutThinking when chatml.EndsWith("<|im_start|>assistant\n", StringComparison.Ordinal) =>
            chatml + "<think>\n\n</think>\n\n",
        ChatFormat.Gemma => chatml
            .Replace("<|im_start|>system\n", "<bos><|turn>system\n")
            .Replace("<|im_start|>user\n", "<|turn>user\n")
            .Replace("<|im_start|>assistant\n", "<|turn>model\n")
            .Replace("\n<|im_end|>", "<turn|>")
            .Replace("<|im_end|>", "<turn|>"),
        _ => chatml,
    };
}
