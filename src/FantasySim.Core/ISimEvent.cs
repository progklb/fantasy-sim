namespace FantasySim.Core
{
    /// <summary>Marks everything that is published on the event bus.</summary>
    public interface ISimEvent
    {
        long Tick { get; }
    }
}
