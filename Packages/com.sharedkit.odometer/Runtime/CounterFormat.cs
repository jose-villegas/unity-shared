namespace Shared.Odometer
{
    public static class CounterFormat
    {
        // Write backwards inside the caller's buffer, including the sign of int.MinValue.
        public static int Write(int value, char[] buffer, bool separators = true, int start = 0)
        {
            var number = System.Math.Abs((long)value);
            var digits = 1;
            for (var n = number; n >= 10; n /= 10)
            {
                digits++;
            }
            var length = digits + (separators ? (digits - 1) / 3 : 0) + (value < 0 ? 1 : 0);
            var end = start + length;
            for (var i = 0; i < digits; i++)
            {
                if (separators && i > 0 && i % 3 == 0)
                {
                    buffer[--end] = ',';
                }
                buffer[--end] = (char)('0' + number % 10);
                number /= 10;
            }
            if (value < 0)
            {
                buffer[start] = '-';
            }
            return length;
        }
    }
}
