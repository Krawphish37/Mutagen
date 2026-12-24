using System.Collections;
using System.Reflection;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Records;
using Mutagen.Bethesda.Testing;
using Noggog;
using Shouldly;
using Xunit;
using FO3 = Mutagen.Bethesda.Fallout3;
using FO4 = Mutagen.Bethesda.Fallout4;
using SK = Mutagen.Bethesda.Skyrim;

namespace Mutagen.Bethesda.UnitTests.Plugins.Records;

/// <summary>
/// What hand-written readers fill is noted under the path that it has on the record
/// </summary>
public class ValuePositionPathTests
{
    // Every path is walked on the record as it was read: each name is a property, each number inside its list
    private static string[] Paths(IMajorRecordGetter record)
    {
        var positions = record.GetValuePositions();
        positions.Unplaced.ShouldBeEmpty();
        var paths = positions.Positions.Where(p => p.Kind != ValuePositionKind.HandRead).Select(p => p.Path).Distinct().ToArray();
        foreach (var path in paths)
        {
            object? value = positions.Record;
            foreach (var part in path.Split('.'))
            {
                var name = part.Split('[')[0];
                var property = value.ShouldNotBeNull(path).GetType().GetProperties(BindingFlags.Instance | BindingFlags.Public)
                    .Concat(value.GetType().GetInterfaces().SelectMany(i => i.GetProperties()))
                    .FirstOrDefault(p => p.Name == name).ShouldNotBeNull(path);
                value = property.GetValue(value);
                if (part.Length == name.Length) continue;
                value = value.ShouldBeAssignableTo<IEnumerable>().ShouldNotBeNull(path).Cast<object>()
                    .ElementAt(int.Parse(part[(name.Length + 1)..^1]));
            }
        }
        return paths;
    }

    private static TGetter Read<TGetter>(IModGetter mod, Func<MemoryStream, IModGetter> read)
        where TGetter : class, IMajorRecordGetter
    {
        var stream = new MemoryStream();
        mod.WriteToBinary(stream);
        return read(new MemoryStream(stream.ToArray())).EnumerateMajorRecords<TGetter>().Single();
    }

    [Fact]
    public void SkyrimPerk()
    {
        var mod = new SK.SkyrimMod(TestConstants.PluginModKey, SK.SkyrimRelease.SkyrimSE);
        var data = new SK.GetIsIDConditionData { RunOnType = SK.Condition.RunOnType.Target };
        data.Object.Link.SetTo(mod.ModKey.MakeFormKey(0x801));
        var condition = new SK.PerkCondition();
        condition.Conditions.Add(new SK.ConditionFloat { ComparisonValue = 1, Data = data });
        var effect = new SK.PerkEntryPointModifyValue { EntryPoint = SK.APerkEntryPointEffect.EntryType.ModAttackDamage, Value = 2 };
        effect.Conditions.Add(condition);
        var perk = mod.Perks.AddNew();
        perk.Effects.Add(effect);
        perk.VirtualMachineAdapter = new SK.PerkAdapter
        {
            Scripts = { new SK.ScriptEntry { Name = "Script", Properties = { new SK.ScriptIntProperty { Name = "Int", Data = 3 } } } },
        };
        var paths = Paths(Read<SK.IPerkGetter>(mod, s => SK.SkyrimMod.CreateFromBinaryOverlay(s, SK.SkyrimRelease.SkyrimSE, mod.ModKey)));
        paths.ShouldContain("Effects[0].EntryPoint");
        paths.ShouldContain("Effects[0].Value");
        paths.ShouldContain("Effects[0].Conditions[0].Conditions[0].Data.Object");
        paths.ShouldContain("Effects[0].Conditions[0].Conditions[0].Data.RunOnType");
        paths.ShouldContain("VirtualMachineAdapter.Scripts[0].Properties[0].Data");
    }

    [Fact]
    public void Fallout4Condition()
    {
        var mod = new FO4.Fallout4Mod(TestConstants.PluginModKey, FO4.Fallout4Release.Fallout4);
        var data = new FO4.FunctionConditionData { Function = FO4.Condition.Function.GetIsID, RunOnType = FO4.Condition.RunOnType.Target };
        data.ParameterOneRecord.SetTo(mod.ModKey.MakeFormKey(0x801));
        mod.Factions.AddNew().Conditions = new ExtendedList<FO4.Condition> { new FO4.ConditionFloat { ComparisonValue = 1, Data = data } };
        var paths = Paths(Read<FO4.IFactionGetter>(mod, s => FO4.Fallout4Mod.CreateFromBinaryOverlay(s, FO4.Fallout4Release.Fallout4, mod.ModKey)));
        paths.ShouldContain("Conditions[0].Data.ParameterOneRecord");
        paths.ShouldContain("Conditions[0].CompareOperator");
    }

    [Fact]
    public void Fallout3ListOfSeveralClasses()
    {
        var mod = new FO3.Fallout3Mod(TestConstants.PluginModKey, FO3.Fallout3Release.Fallout3);
        var script = mod.Scripts.AddNew();
        script.Fields.References.Add(new FO3.ScriptVariableReference { VariableIndex = 1 });
        script.Fields.References.Add(new FO3.ScriptVariableReference { VariableIndex = 2 });
        var paths = Paths(Read<FO3.IScriptGetter>(mod, s => FO3.Fallout3Mod.CreateFromBinaryOverlay(s, FO3.Fallout3Release.Fallout3, mod.ModKey)));
        paths.ShouldContain("Fields.References[1].VariableIndex");
    }
}
