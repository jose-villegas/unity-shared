namespace Shared.Sound
{
    /// <summary>Where the player's volumes are kept between launches: the game's own save.</summary>
    public interface IVolumeStore
    {
        /// <returns>The group's saved volume, or <paramref name="fallback"/> if it was never saved.</returns>
        float Load(string group, float fallback);

        /// <summary>Called on every change, so on every step of a slider's drag.</summary>
        void Save(string group, float volume);
    }
}
