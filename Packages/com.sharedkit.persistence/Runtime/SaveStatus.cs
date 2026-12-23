namespace Shared.Persistence
{
    /// <summary>What became of a request. What to do about it is the game's to decide.</summary>
    public enum SaveStatus
    {
        /// <summary>It is stored, or this is what is stored.</summary>
        Done,

        /// <summary>Nothing is stored under the name.</summary>
        Missing,

        /// <summary>The backend does not accept it. Nothing was changed.</summary>
        Refused,

        /// <summary>What is stored is not what the writer last saw. Nothing was changed.</summary>
        Conflict,

        /// <summary>The backend could not be reached: the request was never sent.</summary>
        Offline,

        /// <summary>The request was sent and no answer came: it may have been carried out.</summary>
        NoAnswer,

        /// <summary>The backend needs the player signed in.</summary>
        NotSignedIn,

        /// <summary>Something is stored and can't be read. It is left as it is.</summary>
        Unreadable,

        /// <summary>What is stored comes from a newer version of the game. It is left as it is.</summary>
        NewerVersion,

        /// <summary>
        /// It didn't work: the disk is full, a file is locked, the save is too large. A write may be stored all the
        /// same, if the trouble came at its very end.
        /// </summary>
        Failed
    }
}
