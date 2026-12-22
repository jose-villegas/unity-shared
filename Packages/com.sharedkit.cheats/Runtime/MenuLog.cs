using System;
using System.Collections.Generic;
using UnityEngine;

namespace Shared.Cheats
{
    internal sealed class MenuLog
    {
        internal readonly struct Message
        {
            internal readonly string Text;
            internal readonly string Trace;
            internal readonly LogType Type;
            internal readonly int Id;

            internal bool Error => Type is LogType.Exception or LogType.Error or LogType.Assert;
            internal string Details => string.IsNullOrEmpty(Trace) ? Text : Text + "\n" + Trace;

            internal Message(string text, string trace, LogType type, int id)
            {
                Text = Limit(text, 4096);
                Trace = Limit(trace, 16384);
                Type = type;
                Id = id;
            }
        }

        private const int Capacity = 100;
        private readonly Message[] _ring = new Message[Capacity];
        private int _head;
        private int _count;

        internal int Revision { get; private set; }
        internal int OldestId => Revision - _count + 1;
        internal Action<string> Copy { get; set; } = text => GUIUtility.systemCopyBuffer = text;

        internal void Receive(string text, string trace, LogType type)
        {
            _ring[_head] = new Message(text, trace, type, ++Revision);
            _head = (_head + 1) % Capacity;
            _count = Math.Min(_count + 1, Capacity);
        }

        internal IEnumerable<Message> Recent()
        {
            for (var priority = 0; priority < 2; priority++)
            {
                for (var i = 1; i <= _count; i++)
                {
                    var message = _ring[(_head + Capacity - i) % Capacity];
                    if (message.Error == (priority == 0))
                    {
                        yield return message;
                    }
                }
            }
        }

        private static string Limit(string text, int length)
        {
            const string mark = "… [truncated]";
            if (text == null || text.Length <= length)
            {
                return text;
            }
            var end = length - mark.Length;
            return text.Substring(0, char.IsHighSurrogate(text[end - 1]) ? end - 1 : end) + mark;
        }
    }
}
