using System;
using System.Collections.Generic;
using NUnit.Framework;

namespace Shared.Persistence.Tests
{
    public sealed class JsonSaveFormatTests
    {
        private readonly JsonSaveFormat format = new();

        // Unity's JsonUtility changes the last digits of some doubles; their bits in a long it keeps.
        [Test]
        public void NumbersComeBackBitForBitAndDoublesAsTheirBits()
        {
            var random = new Random(20261223);
            var numbers = new Numbers { Long = long.MinValue, Unsigned = ulong.MaxValue };
            numbers.Doubles.AddRange(new[]
            {
                0d, -0d, 0.1, 1d / 3, Math.PI, 1e15 + 0.3, 123456789.123456789, double.Epsilon, double.MaxValue,
                double.MinValue, 2.2250738585072014E-308
            });
            var bits = new byte[8];
            while (numbers.Doubles.Count < 5000)
            {
                random.NextBytes(bits);
                var any = BitConverter.ToDouble(bits, 0);
                if (!double.IsNaN(any) && !double.IsInfinity(any))
                {
                    numbers.Doubles.Add(any);
                }

                numbers.Doubles.Add(random.NextDouble() * 1e7);
                numbers.Floats.Add((float)(random.NextDouble() * 1e4));
            }

            numbers.Bits.AddRange(numbers.Doubles.ConvertAll(BitConverter.DoubleToInt64Bits));
            var back = format.Read<Numbers>(format.Write(numbers));

            CollectionAssert.AreEqual(numbers.Bits, back.Bits);
            CollectionAssert.AreEqual(numbers.Floats, back.Floats);
            Assert.AreEqual(numbers.Long, back.Long);
            Assert.AreEqual(numbers.Unsigned, back.Unsigned);
        }

        [Test]
        public void PlainDoublesComeBackNearly()
        {
            var random = new Random(20261223);
            var numbers = new Numbers();
            while (numbers.Doubles.Count < 5000)
            {
                numbers.Doubles.Add(random.NextDouble() * 1e7);
            }

            var back = format.Read<Numbers>(format.Write(numbers));
            var wrong = new List<string>();
            for (var i = 0; i < numbers.Doubles.Count; i++)
            {
                if (Math.Abs(numbers.Doubles[i] - back.Doubles[i]) > numbers.Doubles[i] * 1e-14)
                {
                    wrong.Add($"{numbers.Doubles[i]:R} came back as {back.Doubles[i]:R}");
                }
            }

            Assert.AreEqual(0, wrong.Count, string.Join("\n", wrong.GetRange(0, Math.Min(10, wrong.Count))));
        }

        [Test]
        public void TextComesBackInAnyScript()
        {
            var numbers = new Numbers { Text = "Gr\u00fc\u00dfe \"\u6587\" \\ \n\t\ud83d\ude80" };
            Assert.AreEqual(numbers.Text, format.Read<Numbers>(format.Write(numbers)).Text);
        }

        [Test]
        public void BytesThatAreNotADocumentThrow()
        {
            Assert.That(() => format.Read<Numbers>(new byte[] { (byte)'{', 0xff, (byte)'}' }), Throws.Exception);
            Assert.That(() => format.Read<Numbers>(new[] { (byte)'{' }), Throws.Exception);
        }

        [Serializable]
        private sealed class Numbers
        {
            public List<double> Doubles = new();
            public List<long> Bits = new();
            public List<float> Floats = new();
            public long Long;
            public ulong Unsigned;
            public string Text;
        }
    }
}
