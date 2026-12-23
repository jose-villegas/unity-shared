using System;
using System.Collections.Generic;

namespace Shared.Persistence
{
    /// <summary>The names of the saves there are. Empty unless the status is <see cref="SaveStatus.Done"/>.</summary>
    public sealed class SaveList
    {
        public SaveStatus Status { get; }

        public IReadOnlyList<string> Names { get; }

        /// <summary>Why, for a log.</summary>
        public string Detail { get; }

        public SaveList(SaveStatus status, IReadOnlyList<string> names = null, string detail = null)
        {
            Status = status;
            Names = names ?? Array.Empty<string>();
            Detail = detail;
        }
    }
}
