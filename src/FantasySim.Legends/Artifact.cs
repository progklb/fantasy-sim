using System;
using System.Collections.Generic;
using FantasySim.Core;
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
    }

    /// <summary>One step in an artifact's story.</summary>
    public sealed class ProvenanceEntry
    {
        public long Tick { get; }
        public string Text { get; }
        public ProvenanceEntry(long tick, string text) { Tick = tick; Text = text; }
    }

    /// <summary>
    /// A thing with a name and a past. It is always in exactly one place: in someone's hands, in a community's keeping,
    /// lost on the ground or buried in a grave. Every change of hands is remembered.
    /// </summary>
    public sealed class Artifact
    {
        private readonly List<ProvenanceEntry> _history = new List<ProvenanceEntry>();

        public int Id { get; }
        public string Name { get; }
        public ArtifactKind Kind { get; }
        public string Origin { get; }
        public long MadeTick { get; }
        /// <summary>1 (fine work) to 3 (a wonder).</summary>
        public int Quality { get; }
        /// <summary>How widely it is spoken of, 0..100.</summary>
        public float Fame { get; private set; }

        public ArtifactState State { get; private set; }
        /// <summary>The bearer while <see cref="ArtifactState.Held"/>, otherwise none.</summary>
        public EntityId HolderId { get; private set; }
        /// <summary>The community while <see cref="ArtifactState.Enshrined"/>, otherwise 0.</summary>
        public int KeeperId { get; private set; }
        /// <summary>Where it lies while lost or buried.</summary>
        public GridPoint RestingPlace { get; private set; }

        /// <summary>The community that says this was taken from it, or 0.</summary>
        public int ClaimantId { get; set; }
        /// <summary>How many hands it has passed through.</summary>
        public int Bearers { get; private set; }
        public IReadOnlyList<ProvenanceEntry> History => _history;

        internal Artifact(int id, string name, ArtifactKind kind, string origin, int quality, long tick)
        {
            Id = id; Name = name; Kind = kind; Origin = origin; MadeTick = tick;
            Quality = Math.Max(1, Math.Min(3, quality));
            Fame = Quality * 5f;
            Record(tick, origin);
        }

        public bool IsWeapon => Kind <= ArtifactKind.Staff;

        /// <summary>Bonus to hit and to damage in its bearer's hands.</summary>
        public int Edge => IsWeapon ? Quality : 0;
        /// <summary>Bonus to its bearer's armour.</summary>
        public int Guard => Kind == ArtifactKind.Shield ? Quality + 1 : Kind == ArtifactKind.Ring ? 1 : 0;
        /// <summary>How much it lifts its bearer in the eyes of others.</summary>
        public float Majesty => Fame * 0.06f + (Kind == ArtifactKind.Crown ? 4f : 0f);

        public void AddFame(float amount) => Fame = Math.Max(0f, Math.Min(100f, Fame + amount));

        /// <summary>Adds a line to its story without moving it.</summary>
        public void Record(long tick, string text) => _history.Add(new ProvenanceEntry(tick, text));

        public void GiveTo(EntityId holder, long tick, string how)
        {
            Clear(ArtifactState.Held);
            HolderId = holder;
            Bearers++;
            Record(tick, how);
        }

        public void Enshrine(int community, long tick, string how)
        {
            Clear(ArtifactState.Enshrined);
            KeeperId = community;
            Record(tick, how);
        }

        public void LeaveAt(GridPoint place, bool buried, long tick, string how)
        {
            Clear(buried ? ArtifactState.Buried : ArtifactState.Lost);
            RestingPlace = place;
            Record(tick, how);
        }

        private void Clear(ArtifactState next)
        {
            State = next;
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

        public Artifact Create(string name, ArtifactKind kind, string origin, int quality, long tick)
        {
            var a = new Artifact(_all.Count + 1, name, kind, origin, quality, tick);
            _all.Add(a);
            return a;
        }

        public Artifact? Get(int id) => id > 0 && id <= _all.Count ? _all[id - 1] : null;

        public bool IsNameTaken(string name) => _all.Exists(a => a.Name == name);

        public List<Artifact> HeldBy(EntityId holder) => _all.FindAll(a => a.State == ArtifactState.Held && a.HolderId == holder);

        public List<Artifact> KeptBy(int community) => _all.FindAll(a => a.State == ArtifactState.Enshrined && a.KeeperId == community);
    }
}
