using System;
using UnityEngine;
using UnityEngine.Serialization;

namespace Shared.Leaderboards
{
    /// <summary>Inspector-authored <see cref="ILeaderboardSettings"/>.</summary>
    [CreateAssetMenu(menuName = "Shared/Leaderboard Settings", fileName = "LeaderboardSettings")]
    public sealed class LeaderboardSettings : ScriptableObject, ILeaderboardSettings
    {
        [Tooltip("The players' leaderboard id, from Play Console > Play Games Services > Leaderboards. Builds " +
                 "on the live board send to it; empty, they have no online leaderboard.")]
        [SerializeField, FormerlySerializedAs("_liveBoardId")] private string liveBoardId;

        [Tooltip("The test leaderboard's id. Dev builds send to it, their country scores too; empty, they " +
                 "have no online leaderboard.")]
        [SerializeField, FormerlySerializedAs("_testBoardId")] private string testBoardId;

        [Tooltip("The countries with a board of their own, each its ISO 3166 code (BR) and its board's id. A player " +
                 "whose phone is in a listed country sends to its board as well as the world's, and the scoreboard " +
                 "can show it; a listed country without an id has neither until it gets one, except in builds " +
                 "on the test board, which send their country scores to it.")]
        [SerializeField, FormerlySerializedAs("_countryBoards")] private CountryBoard[] countryBoards = Array.Empty<CountryBoard>();

        public string LiveBoardId => liveBoardId ?? string.Empty;

        public string TestBoardId => testBoardId ?? string.Empty;

        public bool TryGetCountryBoard(string country, out string boardId)
        {
            boardId = string.Empty;
            if (string.IsNullOrEmpty(country) || countryBoards == null)
            {
                return false;
            }

            foreach (var board in countryBoards)
            {
                if (string.Equals(board.Country, country, StringComparison.OrdinalIgnoreCase))
                {
                    boardId = board.BoardId;
                    return true;
                }
            }

            return false;
        }

        [Serializable]
        private struct CountryBoard
        {
            [SerializeField, FormerlySerializedAs("_country")] private string country;
            [SerializeField, FormerlySerializedAs("_boardId")] private string boardId;

            public string Country => country ?? string.Empty;

            public string BoardId => boardId ?? string.Empty;
        }
    }
}
