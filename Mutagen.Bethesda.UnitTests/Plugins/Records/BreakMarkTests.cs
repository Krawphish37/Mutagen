using System.Drawing;
using System.Reflection;
using Mutagen.Bethesda.Fallout4;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Records;
using Shouldly;
using Xunit;
using F3 = Mutagen.Bethesda.Fallout3;
using OB = Mutagen.Bethesda.Oblivion;
using SF = Mutagen.Bethesda.Starfield;
using SK = Mutagen.Bethesda.Skyrim;

namespace Mutagen.Bethesda.UnitTests.Plugins.Records;

/// <summary>
/// The marks of where a file's data ended (Versioning, ...DataTypeState): on a class a mark counts only while nothing
/// is set behind its break
/// </summary>
public class BreakMarkTests
{
    private static readonly FormKey _formKey = FormKey.Factory("000800:BreakMarkTests.esp");

    /// <summary>Every class with breaks, and the property that holds its marks</summary>
    public static IEnumerable<object[]> MarkProperties() =>
        new[] { typeof(OB.OblivionMod), typeof(F3.Fallout3Mod), typeof(SK.SkyrimMod), typeof(Fallout4Mod), typeof(SF.StarfieldMod) }
            .SelectMany(x => x.Assembly.GetTypes())
            .Where(t => t is { IsClass: true, IsAbstract: false, IsPublic: true, IsGenericTypeDefinition: false })
            .SelectMany(t => t.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .Where(p => p is { CanWrite: true, PropertyType.IsEnum: true }
                            && p.PropertyType.DeclaringType == t
                            && (p.Name == "Versioning" || p.Name.EndsWith("DataTypeState"))
                            && Enum.GetNames(p.PropertyType).Contains("Break0"))
                .Select(p => new object[] { t, p.Name }));

    [Theory]
    [MemberData(nameof(MarkProperties))]
    public void NewObjectHoldsNothingBehindItsBreaks(Type type, string property)
    {
        var prop = type.GetProperty(property)!;
        var breaks = Enum.GetNames(prop.PropertyType)
            .Where(n => n.StartsWith("Break"))
            .Aggregate(0L, (all, n) => all | Convert.ToInt64(Enum.Parse(prop.PropertyType, n)));
        var marks = Enum.ToObject(prop.PropertyType, breaks);
        var item = Make(type);

        prop.SetValue(item, marks);

        prop.GetValue(item).ShouldBe(marks);
    }

    [Fact]
    public void EveryKindIsFound()
    {
        MarkProperties().Count().ShouldBeGreaterThan(100);
    }

    [Fact]
    public void OnlyTheBreaksInFrontOfAValueGo()
    {
        const CellLighting.VersioningBreaks all = CellLighting.VersioningBreaks.Break0
            | CellLighting.VersioningBreaks.Break1
            | CellLighting.VersioningBreaks.Break2;
        var lighting = new CellLighting { Versioning = all };

        lighting.NearHeightMid = 500;
        lighting.Versioning.ShouldBe(CellLighting.VersioningBreaks.Break1 | CellLighting.VersioningBreaks.Break2);

        lighting.FarHeightMid = float.Epsilon;
        lighting.Versioning.ShouldBe(default);

        lighting.NearHeightMid = 0;
        lighting.FarHeightMid = 0;
        lighting.Versioning.ShouldBe(all);
    }

    [Fact]
    public void ListsLinksAndObjectsCount()
    {
        var script = new SK.QuestAdapter { Versioning = SK.QuestAdapter.VersioningBreaks.Break0 };
        script.Aliases.Add(new SK.QuestFragmentAlias());
        script.Versioning.ShouldBe(default);

        var linked = new SK.LinkedReferences { Versioning = SK.LinkedReferences.VersioningBreaks.Break0 };
        linked.Reference.SetTo(_formKey);
        linked.Versioning.ShouldBe(default);
        linked.EnumerateFormLinks().Select(l => l.FormKey).ShouldContain(_formKey);

        var condition = new F3.Condition
        {
            Versioning = F3.Condition.VersioningBreaks.Break0 | F3.Condition.VersioningBreaks.Break1
        };
        condition.Reference.SetTo(_formKey);
        condition.EnumerateFormLinks().Select(l => l.FormKey).ShouldContain(_formKey);

        var enchantment = new SK.ObjectEffect(_formKey, SK.SkyrimRelease.SkyrimSE)
        {
            ENITDataTypeState = SK.ObjectEffect.ENITDataType.Break0
        };
        enchantment.WornRestrictions.SetTo(_formKey);
        enchantment.ENITDataTypeState.ShouldBe(default);
    }

    [Fact]
    public void CopyCarriesWhatStandsBehindABreak()
    {
        var changed = new CellLighting { Versioning = CellLighting.VersioningBreaks.Break2, FarHeightMid = 5 };
        changed.DeepCopy().FarHeightMid.ShouldBe(5);

        var blank = new CellLighting { Versioning = CellLighting.VersioningBreaks.Break2 };
        changed.DeepCopyIn(blank);
        changed.FarHeightMid.ShouldBe(0);
        changed.Versioning.ShouldBe(CellLighting.VersioningBreaks.Break2);
        changed.ShouldBe(blank);
    }

    [Fact]
    public void FieldThatTheFormVersionHasNotOpensNothing()
    {
        const MovementType.SPEDDataType marks = MovementType.SPEDDataType.Break0 | MovementType.SPEDDataType.Break1;
        var movement = new MovementType(_formKey, Fallout4Release.Fallout4) { FormVersion = 104, SPEDDataTypeState = marks };

        movement.BackSprint = 5;
        movement.SPEDDataTypeState.ShouldBe(marks);

        movement.FormVersion = 105;
        movement.SPEDDataTypeState.ShouldBe(default);
    }

    /// <summary>The colors of a weather below form version 110 have four times of day, not eight</summary>
    [Fact]
    public void FieldOfAnObjectThatTheFormVersionHasNotOpensNothing()
    {
        const Weather.NAM0DataType marks = Weather.NAM0DataType.Break0 | Weather.NAM0DataType.Break1;
        var weather = new Weather(_formKey, Fallout4Release.Fallout4) { FormVersion = 109, NAM0DataTypeState = marks };

        weather.SkyStaticsColor.LateSunrise = Color.Red;
        weather.FogNearHigh.EarlySunrise = Color.Red;
        weather.NAM0DataTypeState.ShouldBe(marks);

        weather.SkyStaticsColor.Day = Color.Red;
        weather.NAM0DataTypeState.ShouldBe(Weather.NAM0DataType.Break1);

        weather.FormVersion = 110;
        weather.NAM0DataTypeState.ShouldBe(default);
    }

    [Fact]
    public void OblivionWaterDamageDoesNotCountAndCombatStyleFlagsDo()
    {
        var water = new OB.WaterData { Versioning = OB.WaterData.VersioningBreaks.Break3, Damage = 50 };
        water.Versioning.ShouldBe(OB.WaterData.VersioningBreaks.Break3);

        var style = new OB.CombatStyleData { Versioning = OB.CombatStyleData.VersioningBreaks.Break4 };
        style.Flags = OB.CombatStyle.Flag.Advanced;
        style.Versioning.ShouldBe(OB.CombatStyleData.VersioningBreaks.Break4);
        style.Flags = OB.CombatStyle.Flag.DoNotAcquire;
        style.Versioning.ShouldBe(default);
    }

    private static object Make(Type type)
    {
        if (!typeof(IMajorRecordGetter).IsAssignableFrom(type)) return System.Activator.CreateInstance(type)!;
        var ctor = type.GetConstructors()
            .First(c => c.GetParameters() is { Length: 2 } p
                        && p[0].ParameterType == typeof(FormKey)
                        && p[1].ParameterType.IsEnum);
        // The newest release of the game, which has every field
        var release = Enum.GetValues(ctor.GetParameters()[1].ParameterType).Cast<object>().Last();
        return ctor.Invoke([_formKey, release]);
    }
}
