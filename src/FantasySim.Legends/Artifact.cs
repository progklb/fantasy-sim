using System;
using System.Collections.Generic;
using FantasySim.Core;
using FantasySim.Stats;
using Groundwork.Foundation;

namespace FantasySim.Legends
{
    public enum ArtifactKind { Sword, Axe, Hammer, Spear, Dagger, Bow, Staff, Shield, Crown, Ring, Harp, Chalice }

    public enum ArtifactState
    {
        /// <summary>Carried by a living creature.</summary>
        Held,
        /// <summary>Kept in common by a community.</summary>
        Enshrined,
        /// <summary>Lying wherever its last bearer fell.</summary>
        Lost,
        /// <summary>Laid in the ground with its last bearer.</summary>
        Buried,
        /// <summary>Destroyed. Only its story is left.</summary>
        Broken,
    }

    /// <summary>One step in an artifact's story.</summary>
    public sealed class ProvenanceEntry
    {
        public long Tick { get; }
        public string Text { get; }
        /// <summary>What became of it, if this moved it: in whose hands or keeping it was from then on. Null if it stayed where it was, or if the world was saved before this was written down.</summary>
        public ArtifactState? Became { get; }
        /// <summary>Whoever carried it from then on, if anyone did.</summary>
        public EntityId HolderId { get; }
        /// <summary>The community that kept it from then on, or 0.</summary>
        public int KeeperId { get; }
        public ProvenanceEntry(long tick, string text, ArtifactState? became = null, EntityId holder = default, int keeper = 0)
        { Tick = tick; Text = text; Became = became; HolderId = holder; KeeperId = keeper; }
    }

    /// <summary>
    /// A thing with a name and a past. It is always in exactly one place: in someone's hands, in a community's keeping,
    /// lost on the ground or buried in a grave, until it breaks. Every change of hands is remembered.
    /// </summary>
    public sealed class Artifact
    {
        private readonly List<ProvenanceEntry> _history = new List<ProvenanceEntry>();
        private readonly List<EntityId> _bearerIds = new List<EntityId>();
        private readonly List<string> _happened = new List<string>();

        public int Id { get; }
        public string Name { get; }
        /// <summary>What it is today. A few do not stay what they were made as.</summary>
        public ArtifactKind Kind { get; private set; }
        public string Origin { get; }
        public long MadeTick { get; }
        /// <summary>1 (fine work) to 3 (a wonder).</summary>
        public int Quality { get; }
        /// <summary>How widely it is spoken of, 0..100.</summary>
        public float Fame { get; private set; }

        /// <summary>The magic in it, whether or not anyone has noticed.</summary>
        public Enchantment Magic { get; }
        /// <summary>True once people know what it does.</summary>
        public bool IsMagicKnown { get; set; }
        /// <summary>What its magic has lent its bearer so far, to be paid back when they part: ticks of life, or renown.</summary>
        public float Lent { get; set; }
        /// <summary>How many it has made ill, or helped to kill.</summary>
        public int Toll { get; set; }
        /// <summary>Whoever its magic has made fall in love with the bearer.</summary>
        public EntityId BelovedId { get; set; }
        /// <summary>Someone else whose life it has changed, and whose story is not over: a pupil, or whoever was blamed for what it did.</summary>
        public EntityId MarkedId { get; set; }
        /// <summary>The ability that whoever carries it has more of, if it was made for that.</summary>
        public Ability? Lends { get; internal set; }
        /// <summary>How many points of it.</summary>
        public int Lending => Lends == null ? 0 : Quality;
        /// <summary>True if nobody alive knows where it is.</summary>
        public bool IsForgotten { get; set; }
        /// <summary>What it was made as.</summary>
        public ArtifactKind FirstKind { get; }
        public bool HasChanged { get; private set; }
        /// <summary>The earliest that its magic may show itself again.</summary>
        public long NextMomentTick { get; set; }
        /// <summary>True if this has happened before, so that it never happens twice.</summary>
        public bool HasHappened(string moment) => _happened.Contains(moment);
        public void Happened(string moment) => _happened.Add(moment);

        public ArtifactState State { get; private set; }
        /// <summary>The bearer while <see cref="ArtifactState.Held"/>, otherwise none.</summary>
        public EntityId HolderId { get; private set; }
        /// <summary>The community while <see cref="ArtifactState.Enshrined"/>, otherwise 0.</summary>
        public int KeeperId { get; private set; }
        /// <summary>Where it lies while lost or buried.</summary>
        public GridPoint RestingPlace { get; private set; }

        /// <summary>True if it lies in someone's grave, rather than wherever it was hidden.</summary>
        public bool LiesInGrave { get; set; }

        /// <summary>The community that says this was taken from it, or 0.</summary>
        public int ClaimantId { get; set; }
        /// <summary>How many hands it has passed through.</summary>
        public int Bearers { get; private set; }
        /// <summary>Everyone who has carried it, the first of them first. Some come up more than once.</summary>
        public IReadOnlyList<EntityId> BearerIds => _bearerIds;
        public IReadOnlyList<ProvenanceEntry> History => _history;

        internal Artifact(int id, string name, ArtifactKind kind, string origin, int quality, long tick, Enchantment magic)
        {
            Magic = magic;
            Id = id; Name = name; Kind = FirstKind = kind; Origin = origin; MadeTick = tick;
            Quality = Math.Max(1, Math.Min(3, quality));
            Fame = Quality * 5f;
            Record(tick, origin);
        }

        public bool IsWeapon => Kind <= ArtifactKind.Staff;

        /// <summary>Bonus to hit and to damage in its bearer's hands.</summary>
        public int Edge => (IsWeapon ? Quality : 0) + (Magic == Enchantment.Battle ? 2 : 0);
        /// <summary>Bonus to its bearer's armour.</summary>
        public int Guard => Kind == ArtifactKind.Shield ? Quality + 1 : Kind == ArtifactKind.Ring ? 1 : 0;
        /// <summary>How much it lifts its bearer in the eyes of others.</summary>
        public float Majesty => Fame * 0.06f + (Kind == ArtifactKind.Crown ? 4f : 0f) + (Magic == Enchantment.Glory ? 5f : 0f);

        public void AddFame(float amount) => Fame = Math.Max(0f, Math.Min(100f, Fame + amount));

        /// <summary>Adds a line to its story without moving it.</summary>
        public void Record(long tick, string text) => _history.Add(new ProvenanceEntry(tick, text));

        /// <summary>The same for a line about where it went.</summary>
        private void RecordMove(long tick, string text) => _history.Add(new ProvenanceEntry(tick, text, State, HolderId, KeeperId));

        public void GiveTo(EntityId holder, long tick, string how)
        {
            Clear(ArtifactState.Held);
            HolderId = holder;
            Bearers++;
            _bearerIds.Add(holder);
            RecordMove(tick, how);
        }

        public void Enshrine(int community, long tick, string how)
        {
            Clear(ArtifactState.Enshrined);
            KeeperId = community;
            RecordMove(tick, how);
        }

        public void LeaveAt(GridPoint place, bool buried, long tick, string how)
        {
            Clear(buried ? ArtifactState.Buried : ArtifactState.Lost);
            RestingPlace = place;
            RecordMove(tick, how);
        }

        public void Break(GridPoint place, long tick, string how)
        {
            Clear(ArtifactState.Broken);
            RestingPlace = place;
            ClaimantId = 0;
            RecordMove(tick, how);
        }

        /// <summary>It is something else from now on, though it is still the same thing.</summary>
        public void Reshape(ArtifactKind kind, long tick, string how)
        {
            Kind = kind;
            HasChanged = kind != FirstKind;
            Record(tick, how);
        }

        private void Clear(ArtifactState next)
        {
            State = next;
            IsForgotten = false;
            LiesInGrave = false;
            HolderId = EntityId.None;
            KeeperId = 0;
        }

        public override string ToString() => Name;
    }

    /// <summary>All the named things of a world, wherever they are.</summary>
    public sealed class ArtifactRegistry
    {
        private readonly List<Artifact> _all = new List<Artifact>();

        public IReadOnlyList<Artifact> All => _all;

        public Artifact Create(string name, ArtifactKind kind, string origin, int quality, long tick, Enchantment magic = Enchantment.None, Ability? lends = null)
        {
            var a = new Artifact(_all.Count + 1, name, kind, origin, quality, tick, magic) { Lends = lends };
            _all.Add(a);
            return a;
        }

        /// <summary>How many still exist.</summary>
        public int Whole => _all.FindAll(a => a.State != ArtifactState.Broken).Count;

        public Artifact? Get(int id) => id > 0 && id <= _all.Count ? _all[id - 1] : null;

        public bool IsNameTaken(string name) => _all.Exists(a => a.Name == name);

        public List<Artifact> HeldBy(EntityId holder) => _all.FindAll(a => a.State == ArtifactState.Held && a.HolderId == holder);

        public List<Artifact> KeptBy(int community) => _all.FindAll(a => a.State == ArtifactState.Enshrined && a.KeeperId == community);
    }
}
