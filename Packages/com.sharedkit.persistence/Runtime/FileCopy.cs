using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace Shared.Persistence
{
    internal enum FileCopyState
    {
        Whole,

        /// <summary>The write never got to its end, so nobody was told that it was stored.</summary>
        Cut,
        Damaged,

        /// <summary>Laid out by a later version of the package.</summary>
        Newer
    }

    /// <summary>
    /// One of the two files of a save, or its value in PlayerPrefs: a line of 128 bytes,
    /// <c>copy 1 {number} {length} {hash} {check}</c>, and the bytes behind it. The higher number is the later one; the
    /// hash covers the bytes, the check the line. The line is written last: while it is zeros, the write hasn't finished.
    /// </summary>
    internal sealed class FileCopy
    {
        private const string Mark = "copy";
        private const int Layout = 1;
        private const int LineLength = 128;
        private const int CheckLength = 8;
        private const int CheckedLength = LineLength - CheckLength - 1;

        internal string Path { get; private set; }

        internal FileCopyState State { get; private set; }

        internal long Number { get; private set; }

        internal string Revision { get; private set; }

        /// <summary>The bytes behind the line, or the whole file unless the copy is whole.</summary>
        internal byte[] Content { get; private set; }

        /// <summary>Puts a new copy in place of an older one and returns its revision.</summary>
        internal static string Write(FileStream file, long number, byte[] content, Action beforeFinishing)
        {
            var line = LineOf(number, content, out var revision);

            // The content has to be on the disk before the line says so, not only on its way there: a power cut may
            // leave any part of what is on its way.
            file.Write(new byte[LineLength], 0, LineLength);
            file.Write(content, 0, content.Length);
            file.Flush(true);
            beforeFinishing?.Invoke();
            file.Position = 0;
            file.Write(line, 0, LineLength);
            file.Flush(true);
            return revision;
        }

        /// <summary>The line that goes before the bytes of a copy.</summary>
        internal static byte[] LineOf(long number, byte[] content, out string revision)
        {
            var hash = Hash(content, 0, content.Length);
            var start = string.Format(CultureInfo.InvariantCulture, "{0} {1} {2} {3} {4}", Mark, Layout, number,
                content.Length, hash).PadRight(CheckedLength);
            revision = RevisionOf(number, hash);
            return Encoding.ASCII.GetBytes(start + CheckOf(Encoding.ASCII.GetBytes(start)) + "\n");
        }

        internal static FileCopy Parse(string path, byte[] file)
        {
            if (file.Take(LineLength).All(value => value == 0))
            {
                return Broken(path, file, FileCopyState.Cut, 0);
            }

            var line = Encoding.ASCII.GetString(file, 0, Math.Min(file.Length, LineLength));
            var words = line.Split(new[] { ' ', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            if (words.Length > 1 && words[0] == Mark && TryNumber(words[1], out var layout) && layout > Layout)
            {
                return Broken(path, file, FileCopyState.Newer, long.MaxValue);
            }

            // Without its line nobody knows whether it was the later one.
            if (file.Length < LineLength || line[LineLength - 1] != '\n' || words.Length != 6
                || CheckOf(file) != line.Substring(CheckedLength, CheckLength)
                || !TryNumber(words[2], out var number) || !TryNumber(words[3], out var length))
            {
                return Broken(path, file, FileCopyState.Damaged, long.MaxValue);
            }

            if (file.Length - LineLength != length || Hash(file, LineLength, file.Length - LineLength) != words[4])
            {
                return Broken(path, file, FileCopyState.Damaged, number);
            }

            var content = new byte[length];
            Array.Copy(file, LineLength, content, 0, length);
            return new FileCopy
            {
                Path = path, Number = number, Revision = RevisionOf(number, words[4]), Content = content
            };
        }

        private static FileCopy Broken(string path, byte[] file, FileCopyState state, long number)
        {
            return new FileCopy
            {
                Path = path, State = state, Number = number, Content = file,
                Revision = "broken-" + Hash(file, 0, file.Length).Substring(0, 16)
            };
        }

        private static string CheckOf(byte[] line)
        {
            return Hash(line, 0, CheckedLength).Substring(0, CheckLength);
        }

        private static string Hash(byte[] bytes, int start, int length)
        {
            using var sha = SHA256.Create();
            return string.Concat(sha.ComputeHash(bytes, start, length)
                .Select(value => value.ToString("x2", CultureInfo.InvariantCulture)));
        }

        private static string RevisionOf(long number, string hash)
        {
            return number.ToString(CultureInfo.InvariantCulture) + "-" + hash.Substring(0, 16);
        }

        private static bool TryNumber(string word, out long number)
        {
            return long.TryParse(word, NumberStyles.None, CultureInfo.InvariantCulture, out number);
        }
    }
}
