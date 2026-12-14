using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

namespace Shared.Leaderboards
{
    /// <summary>
    /// <see cref="IUnsentScoreStore"/> as one PlayerPrefs string under the game's key, each board's
    /// <c>target:score</c>, separated by <c>;</c> (<c>Live:41250;Live/BR:41250</c>).
    /// </summary>
    public sealed class PlayerPrefsUnsentScoreStore : IUnsentScoreStore
    {
        private readonly string key;

        /// <summary>The PlayerPrefs key the scores are kept under, the game's own.</summary>
        public PlayerPrefsUnsentScoreStore(string key)
        {
            if (string.IsNullOrEmpty(key))
            {
                throw new ArgumentException("The store needs a PlayerPrefs key.", nameof(key));
            }

            this.key = key;
        }

        public bool TryLoad(LeaderboardTarget target, out long score)
        {
            return Read().TryGetValue(target, out score);
        }

        // Saved at once: the score is waiting because the app may not get another chance this launch.
        public void Write(LeaderboardTarget target, long score)
        {
            var kept = Read();
            kept[target] = score;
            Save(kept);
        }

        public void Clear(LeaderboardTarget target)
        {
            var kept = Read();
            if (kept.Remove(target))
            {
                Save(kept);
            }
        }

        /// <summary>The kept scores in a stored string; an entry that doesn't read is skipped.</summary>
        public static Dictionary<LeaderboardTarget, long> Parse(string stored)
        {
            var kept = new Dictionary<LeaderboardTarget, long>();
            foreach (var entry in (stored ?? string.Empty).Split(';'))
            {
                var split = entry.LastIndexOf(':');
                if (split <= 0
                    || !TryParseTarget(entry.Substring(0, split), out var target)
                    || !long.TryParse(entry.Substring(split + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out var score))
                {
                    continue;
                }

                kept[target] = score;
            }

            return kept;
        }

        public static string Format(IReadOnlyDictionary<LeaderboardTarget, long> kept)
        {
            var text = new StringBuilder();
            foreach (var (target, score) in kept)
            {
                if (text.Length > 0)
                {
                    text.Append(';');
                }

                text.Append(target).Append(':').Append(score.ToString(CultureInfo.InvariantCulture));
            }

            return text.ToString();
        }

        private static bool TryParseTarget(string text, out LeaderboardTarget target)
        {
            target = default;
            var slash = text.IndexOf('/');
            var boardText = slash < 0 ? text : text.Substring(0, slash);
            if (!Enum.TryParse(boardText, out LeaderboardBoard board) || !Enum.IsDefined(typeof(LeaderboardBoard), board))
            {
                return false;
            }

            target = slash < 0 ? LeaderboardTarget.World(board) : LeaderboardTarget.In(board, text.Substring(slash + 1));
            return true;
        }

        private Dictionary<LeaderboardTarget, long> Read()
        {
            return Parse(PlayerPrefs.GetString(key, string.Empty));
        }

        private void Save(IReadOnlyDictionary<LeaderboardTarget, long> kept)
        {
            if (kept.Count == 0)
            {
                PlayerPrefs.DeleteKey(key);
            }
            else
            {
                PlayerPrefs.SetString(key, Format(kept));
            }

            PlayerPrefs.Save();
        }
    }
}
