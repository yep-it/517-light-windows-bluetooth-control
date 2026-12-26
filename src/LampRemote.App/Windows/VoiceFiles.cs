using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;

namespace LampRemote.Windows;

/// <summary>The speech engine and its English model. They are inside the exe and unpacked when voice control is first switched on.</summary>
public sealed class VoiceFiles(string folder)
{
    const string Version = "vosk-0.3.38-en-us-0.15"; // to be changed with either of them
    static readonly Lock gate = new();
    static bool loaded;

    /// <summary>Slow at the first call. Returns the folder of the model.</summary>
    public string Prepare()
    {
        lock (gate)
        {
            string files = Path.Combine(folder, Version);
            if (!Directory.Exists(files)) Unpack(files);
            if (!loaded)
            {
                // libvosk needs the others, and Windows would not look for them in this folder.
                foreach (string name in new[] { "libwinpthread-1", "libgcc_s_seh-1", "libstdc++-6", "libvosk" })
                    NativeLibrary.Load(Path.Combine(files, "engine", name + ".dll"));
                loaded = true;
            }
            return Directory.GetDirectories(Path.Combine(files, "model")).Single();
        }
    }

    /// <summary>Under another name first, so that an interrupted start never leaves half of it.</summary>
    static void Unpack(string files)
    {
        string unfinished = files + ".new";
        if (Directory.Exists(unfinished)) Directory.Delete(unfinished, recursive: true);
        foreach (string part in new[] { "engine", "model" })
        {
            using var stream = typeof(VoiceFiles).Assembly.GetManifestResourceStream($"voice-{part}.zip")!;
            using var zip = new ZipArchive(stream);
            zip.ExtractToDirectory(Path.Combine(unfinished, part));
        }
        Directory.Move(unfinished, files);
    }
}
