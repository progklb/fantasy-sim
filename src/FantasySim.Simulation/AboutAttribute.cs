using System;

namespace FantasySim.Simulation
{
    /// <summary>What something does, in words that also appear in the settings file.</summary>
    [AttributeUsage(AttributeTargets.Field)]
    public class AboutAttribute : Attribute
    {
        public string Text { get; }
        public AboutAttribute(string text) { Text = text; }
    }
}
