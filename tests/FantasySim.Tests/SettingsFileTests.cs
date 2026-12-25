using System.Reflection;
using FantasySim.Simulation;
using Xunit;

namespace FantasySim.Tests;

/// <summary>One file with every switch and knob, which explains itself and says what is wrong with it.</summary>
public class SettingsFileTests
{
    private static string Write(SimulationConfig config)
    {
        var to = new StringWriter();
        SettingsFile.Write(config, to);
        return to.ToString();
    }

    private static SimulationConfig Read(string file)
    {
        var config = new SimulationConfig();
        SettingsFile.Read(config, new StringReader(file));
        return config;
    }

    private static IEnumerable<(PropertyInfo Group, PropertyInfo Knob)> Knobs()
        => typeof(WorldTuning).GetProperties().SelectMany(g => g.PropertyType.GetProperties().Select(k => (g, k)));

    [Fact]
    public void EverySwitchAndKnob_ComesBackAsItWasWritten()
    {
        var config = new SimulationConfig { Systems = WorldSystems.All & ~(WorldSystems.War | WorldSystems.Spells) };
        foreach (var (group, knob) in Knobs())
        {
            var about = knob.GetCustomAttribute<KnobAttribute>()!;
            float middle = (about.Min + about.Max) / 2f;
            knob.SetValue(group.GetValue(config.Tuning), knob.PropertyType == typeof(int) ? (object)(int)middle : middle);
        }
        string file = Write(config);
        var again = Read(file);
        Assert.Equal(config.Systems, again.Systems);
        Assert.Equal(file, Write(again));
        Assert.NotEqual(file, Write(new SimulationConfig()));
    }

    [Fact]
    public void EveryKnob_SaysWhatItDoes_AndStartsWithinItsRange()
    {
        var tuning = new WorldTuning();
        foreach (var (group, knob) in Knobs())
        {
            var about = knob.GetCustomAttribute<KnobAttribute>();
            Assert.True(about != null, $"{group.Name}.{knob.Name} has no [Knob]");
            Assert.InRange(Convert.ToSingle(knob.GetValue(group.GetValue(tuning))), about!.Min, about.Max);
            Assert.EndsWith(".", about.Text);
        }
        foreach (var system in WorldSystemsInfo.Each)
            Assert.NotNull(typeof(WorldSystems).GetField(system.ToString())!.GetCustomAttribute<AboutAttribute>());
    }

    [Fact]
    public void WhatAFileLeavesOut_StaysAsItIs()
    {
        var config = Read("# A quiet world\n[war]\non = no # not today\n\n[ENCHANTMENTS]\nmad act chance = 0.5\n");
        Assert.Equal(WorldSystems.All & ~WorldSystems.War, config.Systems);
        Assert.Equal(0.5f, config.Tuning.Enchantments.MadActChance);
        Assert.Equal(new WorldTuning().Enchantments.Madness, config.Tuning.Enchantments.Madness);
    }

    [Theory]
    [InlineData("[wars]", "Line 1", "wars")]
    [InlineData("\n[war]\nlargest army = 5", "Line 3", "largest army")]
    [InlineData("[war]\nlargest band = 5000", "Line 2", "2 to 60")]
    [InlineData("[war]\nlargest band = 7.5", "Line 2", "whole number")]
    [InlineData("[war]\nlargest band = many", "Line 2", "many")]
    [InlineData("[war]\non = maybe", "Line 2", "yes or no")]
    [InlineData("[war]\nlargest band", "Line 2", "equals")]
    [InlineData("[people]\non = no", "Line 2", "no setting")]
    public void AMistake_IsPointedOut_AndNothingChanges(string file, string line, string what)
    {
        var config = new SimulationConfig();
        string before = Write(config);
        var e = Assert.Throws<FormatException>(() => SettingsFile.Read(config, new StringReader("[trade]\non = no\nwork yield = 2\n" + file)));
        Assert.Contains(line.Replace("Line 1", "Line 4").Replace("Line 2", "Line 5").Replace("Line 3", "Line 6"), e.Message);
        Assert.Contains(what, e.Message);
        Assert.Equal(before, Write(config));
    }

    [Fact]
    public void ASettingBeforeTheFirstSection_IsAMistake()
        => Assert.Contains("[section]", Assert.Throws<FormatException>(() => Read("on = no")).Message);
}
