using FantasySim.Core;

namespace FantasySim.Beliefs
{
    public enum PrayerKind { Food, Rain, Healing, Protection }

    /// <summary>Something a community is asking the gods for. It stays open until it is answered or people give up.</summary>
    public sealed class Prayer
    {
        public int Id { get; }
        public PrayerKind Kind { get; }
        public int CommunityId { get; }
        /// <summary>The person who first asked.</summary>
        public EntityId PetitionerId { get; }
        public long OpenedTick { get; }
        /// <summary>How many times it has been prayed.</summary>
        public int Voices { get; set; } = 1;
        /// <summary>True once the chronicle has noted it, so it is not noted twice.</summary>
        public bool IsWidelyKnown { get; set; }

        public Prayer(int id, PrayerKind kind, int community, EntityId petitioner, long tick)
        {
            Id = id; Kind = kind; CommunityId = community; PetitionerId = petitioner; OpenedTick = tick;
        }

        public static string Describe(PrayerKind kind)
        {
            switch (kind)
            {
                case PrayerKind.Food: return "food";
                case PrayerKind.Rain: return "rain";
                case PrayerKind.Healing: return "healing";
                default: return "protection";
            }
        }
    }
}
