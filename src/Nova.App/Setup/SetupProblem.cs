using System.Net.Http;

namespace Nova.App.Setup;

/// <summary>
/// Puts a failed install, update or removal into words a person can act on: what happened in
/// ordinary terms, what to try, and, small, the technical detail to quote if it keeps happening.
/// </summary>
internal static class SetupProblem
{
    // Windows' own codes for the file problems people can do something about.
    private const int InUse = unchecked((int)0x80070020), Locked = unchecked((int)0x80070021);
    private const int DiskFull = unchecked((int)0x80070070), HandleDiskFull = unchecked((int)0x80070027);

    public static string Headline(bool removing) => removing ? "Nova could not be removed" : "Nova could not be set up";

    /// <summary>What went wrong and what to try, in a sentence or two.</summary>
    public static string Words(Exception e, bool removing)
    {
        var what = e switch
        {
            IOException io when io.HResult is InUse or Locked =>
                "A Nova file is still in use. Close Nova and anything using its folder.",
            IOException io when io.HResult is DiskFull or HandleDiskFull =>
                "There is not enough free space on the disk. Free some up.",
            UnauthorizedAccessException =>
                "Windows would not let Nova change one of its files or settings. Make sure its folder is not open or protected.",
            FileNotFoundException or DirectoryNotFoundException =>
                "A file Nova needed could not be found; something may have moved it.",
            HttpRequestException or TaskCanceledException =>
                "Nova could not reach the download. Check your internet connection.",
            InvalidDataException =>
                "A file did not unpack properly.",
            _ => "Something unexpected went wrong. If it keeps happening, restart your computer first.",
        };

        var safe = removing
            ? "Try again to finish removing it."
            : "Your settings and history are safe. Try again when ready.";
        return $"{what} {safe}";
    }

    /// <summary>One short line of detail, to quote in a report: the kind of problem and its code.</summary>
    public static string Detail(Exception e) => $"{e.GetType().Name}, code 0x{e.HResult:X8}";
}
