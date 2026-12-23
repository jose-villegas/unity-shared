using System;
using System.Globalization;
using System.Text;

namespace Shared.Persistence
{
    /// <summary>
    /// What is stored: one line of text, <c>save 1 json 3 {id} {time}</c>, and the document behind it. The line holds the
    /// layout, the format, the document's version, a random id of this one save, by which it is recognised after a lost
    /// answer, and the time in milliseconds since 1970.
    /// </summary>
    internal readonly struct SaveEnvelope
    {
        private const string Mark = "save";
        private const int Layout = 1;
        private const int LongestLine = 256;

        internal readonly string Format;
        internal readonly int Version;
        internal readonly string Id;
        internal readonly DateTime SavedAtUtc;

        internal SaveEnvelope(string format, int version, string id, DateTime savedAtUtc)
        {
            Format = format;
            Version = version;
            Id = id;
            SavedAtUtc = savedAtUtc;
        }

        internal byte[] Wrap(byte[] document)
        {
            var time = new DateTimeOffset(SavedAtUtc).ToUnixTimeMilliseconds();
            var line = Encoding.ASCII.GetBytes(string.Format(CultureInfo.InvariantCulture, "{0} {1} {2} {3} {4} {5}\n",
                Mark, Layout, Format, Version, Id, time));
            var bytes = new byte[line.Length + document.Length];
            line.CopyTo(bytes, 0);
            document.CopyTo(bytes, line.Length);
            return bytes;
        }

        /// <summary>
        /// Takes the line off. False for a layout of a later version of this package; throws on what is no save.
        /// </summary>
        internal static bool TryUnwrap(byte[] bytes, out SaveEnvelope envelope, out byte[] document)
        {
            envelope = default;
            document = null;
            var end = Array.IndexOf(bytes, (byte)'\n', 0, Math.Min(bytes.Length, LongestLine));
            var words = end < 0 ? Array.Empty<string>() : Encoding.ASCII.GetString(bytes, 0, end).Split(' ');
            if (words.Length < 2 || words[0] != Mark)
            {
                throw new FormatException("It doesn't begin like a save.");
            }

            if (Number(words[1]) > Layout)
            {
                return false;
            }

            if (words.Length != 6)
            {
                throw new FormatException("Its first line is damaged.");
            }

            envelope = new SaveEnvelope(words[2], checked((int)Number(words[3])), words[4],
                DateTimeOffset.FromUnixTimeMilliseconds(Number(words[5])).UtcDateTime);
            document = new byte[bytes.Length - end - 1];
            Array.Copy(bytes, end + 1, document, 0, document.Length);
            return true;
        }

        private static long Number(string word)
        {
            return long.Parse(word, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
        }
    }
}
