using System.Threading;
using System.Threading.Tasks;

namespace Shared.Persistence
{
    /// <summary>
    /// One saved document, read and written whole. Requests are carried out one after another, in the order they were
    /// made. Cancelling one ends the wait for its answer, not the request, and is the only thing that throws.
    /// </summary>
    public interface ISaveDocument<T> where T : class
    {
        /// <summary>
        /// Reads what is stored. An <see cref="SaveStatus.Unreadable"/> one brings the state before it, if the backend
        /// has one that can be read; if there is one and it can't, the detail says so. What it brings counts as seen when
        /// the game's code behind its await runs, not when it arrives. Behind <c>Task.WhenAll</c> that code runs later, and
        /// the load counts as seen before the game reads it: ask for no save in between. A load that was cancelled changes
        /// nothing, and one that is older than a save's answer doesn't let later saves through.
        /// </summary>
        Task<SaveAnswer<T>> LoadAsync(CancellationToken ct = default);

        /// <summary>
        /// The same without holding up the caller, for a screen that is shown meanwhile. Over a backend that is
        /// <see cref="BackendTraits.Inline"/> and may be called from <see cref="BackendTraits.AnyThread"/> a worker reads
        /// the save and runs the type's upgrades, so these must not touch Unity objects. Over any other backend it is
        /// <see cref="LoadAsync"/>. Another request that needs its answer on return waits for it.
        /// </summary>
        Task<SaveAnswer<T>> LoadOnWorkerAsync(CancellationToken ct = default);

        /// <summary>
        /// Stores the document if what is stored is still what the game last loaded, saved or was told of
        /// (<see cref="Rebase(SaveAnswer{T})"/>), or if nothing is stored and it knows of nothing.
        /// <para>
        /// While one save is under way only the newest of the later ones waits; it answers for those it replaced. After
        /// <see cref="SaveStatus.Refused"/> or <see cref="SaveStatus.Conflict"/> every save gets that same answer until
        /// the game says that it has seen it, with <see cref="Rebase(SaveAnswer{T})"/> or a load. A save asked for
        /// before a load's answer was seen follows the state known before it, so it gets <see cref="SaveStatus.Conflict"/>
        /// if another one is stored.
        /// </para>
        /// </summary>
        /// <param name="whole">Belongs to the document from here on: hand over a copy the game no longer changes.</param>
        Task<SaveAnswer<T>> SaveAsync(T whole, CancellationToken ct = default);

        /// <summary>
        /// Removes the save and the state before it. Before the game has loaded, saved or been told of anything, that is
        /// whatever is there. After that it is only what the game knows: <see cref="SaveStatus.Conflict"/> says that
        /// another state is stored. An unreadable save or one of a newer version is removed once the game has that answer.
        /// </summary>
        Task<SaveAnswer<T>> DeleteAsync(CancellationToken ct = default);

        /// <summary>
        /// Moves a save that is <see cref="SaveStatus.Unreadable"/> or of a <see cref="SaveStatus.NewerVersion"/> to a
        /// name of its own, <c>name.kept-...</c>, which the answer's detail gives. If the backend has the state before
        /// it, that is kept too, under the same name with <c>-older</c> behind it; if it can't be, nothing is moved.
        /// After it the document is missing and can be saved. One that can be read stays, and the answer is
        /// <see cref="SaveStatus.Conflict"/>.
        /// </summary>
        Task<SaveAnswer<T>> SetAsideAsync(CancellationToken ct = default);

        /// <summary>
        /// The player gives up a save that is <see cref="SaveStatus.Unreadable"/> or of a
        /// <see cref="SaveStatus.NewerVersion"/>, with the state before it: the next save takes its place in one step, if
        /// what is stored is still exactly what this answer was about. Until that save is stored, a state before it that
        /// can be read stays. A game's own backend that itself refuses to write over damage takes no such save: there,
        /// delete what was given up.
        /// </summary>
        void GiveUp(SaveAnswer<T> seen);

        /// <summary>
        /// The game has seen this answer: the next save follows the state it brought. Taking that state over or saving
        /// its own again is up to the game.
        /// </summary>
        void Rebase(SaveAnswer<T> seen);

        /// <summary>The same for a state that came another way, as the answer to a server's own command.</summary>
        void Rebase(Saved<T> seen);
    }
}
