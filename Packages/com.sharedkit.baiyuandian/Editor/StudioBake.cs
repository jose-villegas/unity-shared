using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEditor.Build;
using UnityEditor.PackageManager;
using Debug = UnityEngine.Debug;

namespace Shared.Baiyuandian.Editor
{
    internal static class StudioBake
    {
        private static string Source => Path.Combine(
            PackageInfo.FindForAssembly(typeof(StudioBake).Assembly).resolvedPath, "Source~");

        private static string Baker => Path.Combine(
            PackageInfo.FindForAssembly(typeof(IntroVideo.IntroVideo).Assembly).resolvedPath, "Tools~", "bake.js");

        private static string Cache
        {
            get
            {
                var location = Environment.GetEnvironmentVariable("BAIYUANDIAN_CACHE");
                if (string.IsNullOrEmpty(location))
                {
                    location = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                    if (string.IsNullOrEmpty(location))
                    {
                        location = "Library";
                    }
                    location = Path.Combine(location, "SharedKit", "Baiyuandian");
                }
                return Path.GetFullPath(location);
            }
        }

        internal static string Preview()
        {
            var file = Output(BaiyuandianIntro.BaseRate);
            return Ready(file) ? file : null;
        }

        internal static string Video(int rate = BaiyuandianIntro.BaseRate)
        {
            return EnsureVideo(Output(rate), work => Render(work, rate));
        }

        internal static string EnsureVideo(string file, Action<string> render)
        {
            var folder = Path.GetDirectoryName(file);
            Directory.CreateDirectory(folder);
            using var lease = Lock(file + ".lock");
            if (Ready(file))
            {
                Debug.Log($"Baiyuandian cache hit: {file}");
                return file;
            }

            var work = Path.Combine(folder, Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(work);
            try
            {
                Debug.Log($"Baking Baiyuandian: {file}");
                render(work);
                var video = Path.Combine(work, BaiyuandianIntro.FileName);
                if (!File.Exists(video) || new FileInfo(video).Length == 0)
                {
                    throw new BuildFailedException("Baiyuandian: the renderer produced no video.");
                }
                File.Delete(file);
                File.Move(video, file);
                File.WriteAllText(file + ".sha256", Checksum(file));
                return file;
            }
            finally
            {
                Directory.Delete(work, true);
            }
        }

        internal static string Fingerprint(string source, string baker)
        {
            using var sha = SHA256.Create();
            var manifest = new StringBuilder();
            var files = Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories)
                .OrderBy(path => path, StringComparer.Ordinal).Append(baker);
            foreach (var path in files)
            {
                using var input = File.OpenRead(path);
                var name = path == baker ? "bake.js" : path.Substring(source.Length + 1).Replace('\\', '/');
                manifest.Append(name).Append(':').Append(BitConverter.ToString(sha.ComputeHash(input))).Append('\n');
            }
            return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(manifest.ToString()))).Replace("-", "");
        }

        private static string Output(int rate)
        {
            return Path.Combine(Cache, Fingerprint(Source, Baker) + "-" + rate + ".mp4");
        }

        private static bool Ready(string path)
        {
            var stamp = path + ".sha256";
            return File.Exists(path) && File.Exists(stamp) && File.ReadAllText(stamp) == Checksum(path);
        }

        private static string Checksum(string path)
        {
            using var sha = SHA256.Create();
            using var input = File.OpenRead(path);
            return BitConverter.ToString(sha.ComputeHash(input));
        }

        // Different Unity projects may request the same render concurrently.
        private static FileStream Lock(string path)
        {
            var timer = Stopwatch.StartNew();
            while (true)
            {
                try
                {
                    return File.Open(path, FileMode.OpenOrCreate, FileAccess.Write, FileShare.None);
                }
                catch (IOException) when (timer.Elapsed.TotalMinutes < 21)
                {
                    System.Threading.Thread.Sleep(500);
                }
            }
        }

        private static void Render(string work, int rate)
        {
            var node = Environment.GetEnvironmentVariable("NODE") ?? "node";
            var start = new ProcessStartInfo(node, $"render.js \"{Baker}\" \"{work}\" {rate}")
            {
                WorkingDirectory = Source,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardError = true
            };
            using var process = Process.Start(start);
            var errors = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(1200000))
            {
                process.Kill();
                throw new BuildFailedException("Baiyuandian: video rendering exceeded twenty minutes.");
            }
            if (process.ExitCode != 0)
            {
                throw new BuildFailedException($"Baiyuandian: check Node 22+, Chrome and ffmpeg. {errors.Result}");
            }
        }
    }
}
