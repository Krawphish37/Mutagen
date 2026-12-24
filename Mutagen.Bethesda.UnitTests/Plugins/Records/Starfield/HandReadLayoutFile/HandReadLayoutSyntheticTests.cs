using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Starfield;
using Noggog;
using Shouldly;
using Xunit;

namespace Mutagen.Bethesda.UnitTests.Plugins.Records.Starfield.HandReadLayoutFile;

// C186 step 2: the layout file's paths that Starfield.esm and the official plugins never use (six placed trap types,
// perk entry point functions 4/6/7/11/12 and two-float values, unknown-target
// OMODs, VMAD object format 1, bool list properties; C47: a package's topic data input with a topic subtype, the four
// instance naming rule classes Data lacks, an NVMI tail each way, volume enders of type 11), held against what
// Mutagen writes and reads back. Runs without game data, so the file is checked in every test run. C84: also held to
// Mutagen's value positions of every record written, and the C84 layouts' every path (NVNM with both parents and both
// sides of form version 493, SFTR's grids, XTRV, the XCZA owners, a patrol's TNAM).
public class HandReadLayoutSyntheticTests
{
    private static readonly string[] Targets =
    [
        "RecordPARW/SubNAME/FormIDProjectile", "RecordPBEA/SubNAME/FormIDProjectile", "RecordPFLA/SubNAME/FormIDProjectile",
        "RecordPCON/SubNAME/FormIDProjectile", "RecordPBAR/SubNAME/FormIDProjectile", "RecordPMIS/SubNAME/FormIDProjectile",
        "RecordPGRE/SubNAME/FormIDProjectile", "RecordPHZD/SubNAME/FormIDHazard",
        "RecordPERK/SegmentsRanks/SegmentsEffects/AnyOrder/SubDATA/Switch/Case2/Switch/Case4",
        "RecordPERK/SegmentsRanks/SegmentsEffects/AnyOrder/SubDATA/Switch/Case2/Switch/Case12/ConstModification",
        "RecordPERK/SegmentsRanks/SegmentsEffects/AnyOrder/SubDATA/Switch/Case2/Switch/Case6/ConstNegative",
        "RecordPERK/SegmentsRanks/SegmentsEffects/AnyOrder/SubDATA/Switch/Case2/Switch/Case7/ConstNegative",
        "RecordPERK/SegmentsRanks/SegmentsEffects/AnyOrder/SubDATA/Switch/Case2/Switch/Case11",
        "RecordPERK/SegmentsRanks/SegmentsEffects/AnyOrder/SubEPFD/Switch/Case1,2,3/Switch/Case2/F32Value2",
        "RecordPERK/SegmentsRanks/SegmentsEffects/AnyOrder/SubEPFD/Switch/Case4/F32To",
        "RecordPERK/SegmentsRanks/SegmentsEffects/AnyOrder/SubEPFD/Switch/Case11/ZStringText",
        "RecordOMOD/SubDATA/Switch/Default/ConstObjectModificationTargetName",
        "Define/Switch/Case1/FormIDObject",
        "Define/Switch/Case15/RepeatData/U8.",
        // C47: hand-read lists the official plugins never use
        "RecordPACK/SegmentsData/SubANAM/Switch/CaseTopic",
        "RecordPACK/SegmentsData/Switch/CaseTopic/SubTPIC/BytesTPIC",
        "Define/SubRepeatPDTO/Switch/Case1/I32Subtype.TypeInt",
        "RecordINNR/ObjectRules/Switch/Case0",
        "RecordINNR/ObjectRules/Switch/Case36",
        "RecordINNR/ObjectRules/Switch/Case46",
        "RecordINNR/ObjectRules/Switch/Case47",
        "RecordNAVI/SubRepeatNVMI/IfMore/RepeatUnknown2/U32Unknown7",
        "RecordNAVI/SubRepeatNVMI/IfMore/Switch/Default/ObjectUnknown3/RepeatUnknown3/P3I16.", "RecordNAVI/SubRepeatNVMI/IfMore/Switch/Case0/NullUnknown3",
        "RecordNAVI/SubRepeatNVMI/IfMore/ObjectPathingCell/Switch/Case0/FormIDParentCell",
        "RecordNAVI/SubRepeatNVMI/IfMore/ObjectPathingCell/Switch/Default/ObjectGrid/I16X", "RecordNAVI/SubRepeatNVMI/IfMore/U8Unknown5",
        "AnyRecordBFCB/SegmentsComponents/TypeSwitch/CaseVolumesComponent/SubVLMS/RepeatItems/ObjectEnder/Switch/Case11",
        // C57: the record header of every record written, and the plugin header
        "Header/I32MajorRecordFlagsRaw", "Header/BitIsDeleted", "Header/BitIsCompressed", "Header/ViewStarfieldMajorRecordFlags",
        "Header/ViewMajorFlags", "Header/FormIDFormKey", "Header/U32VersionControl", "Header/U16FormVersion", "Header/U16Version2",
        "HeaderTES4/U32Flags", "HeaderTES4/U32FormID", "HeaderTES4/I32Version", "HeaderTES4/U16FormVersion", "HeaderTES4/U16Version2",
        "RecordTES4/SegmentsMasterReferences",
        // C57: an NPC's race overrides (ONA2), with some sections and not others
        "RecordNPC_/SubONA2/Switch/Case0x01/ObjectSize/U8Size", "RecordNPC_/SubONA2/Switch/Default/NullUnknown1",
        "RecordNPC_/SubONA2/Switch/Case0x04/ObjectUnknown2/F32Unknown",
        "RecordNPC_/SubONA2/Switch/Case0x10/ObjectFlag/U64RaceDataFlags",
        "RecordNPC_/SubONA2/Switch/Case0x40/ObjectGeneral/U32ActiveOverrides", "Define/GuidStart",
        "RecordNPC_/SubONA2/Switch/Default/NullUnknown7",
        // C84
        "AnyRecordNVNM/SubNVNM/U32NavmeshVersion", "AnyRecordNVNM/SubNVNM/ObjectParent/Switch/Case0/FormIDUnusedWorldspaceParent",
        "AnyRecordNVNM/SubNVNM/ObjectParent/Switch/Default/ObjectCoordinates/I16Y",
        "AnyRecordNVNM/SubNVNM/RepeatVertices/Versioning/from", "AnyRecordNVNM/SubNVNM/RepeatVertices/Versioning/below",
        "AnyRecordNVNM/SubNVNM/RepeatVertices/Versioning/I32Unknown", "AnyRecordNVNM/SubNVNM/RepeatTriangles/U16CoverFlags",
        "AnyRecordNVNM/SubNVNM/RepeatEdgeLinks/I8Unknown2", "AnyRecordNVNM/SubNVNM/RepeatDoorTriangles/FormIDDoor",
        "AnyRecordNVNM/SubNVNM/RepeatCover/U64Data", "AnyRecordNVNM/SubNVNM/RepeatCoverTriangleMappings/U16TriangleEdge",
        "AnyRecordNVNM/SubNVNM/RepeatWaypoints/I32Unknown", "AnyRecordNVNM/SubNVNM/ObjectGridMaxDistance/F32Y",
        "AnyRecordNVNM/SubNVNM/RepeatGridArrays/RepeatGridCell/I16.", "AnyRecordNVNM/SubNVNM/U32CrcHash",
        "AnyRecordNVNM/SubNVNM/I32Unknown3",
        "RecordSFTR/SubFNAM/RepeatSurfacePatterns/FormID.", "RecordSFTR/SubGNAM/BytesGNAM",
        "RecordSFTR/SubFNAM/RepeatSurfacePatterns2/FormID.", "RecordSFTR/SubGNAM/BytesGNAM2",
        "AnyRecordXTRV/SubXTRV/FormIDTraversal", "AnyRecordXTRV/SubXTRV/Versioning/from", "AnyRecordXTRV/SubXTRV/Versioning/BytesUnknown",
        "AnyRecordXCZR,XCZC,XCZA/SegmentsPlacedObjectXCZRXCZA/SubXCZR/FormIDXCZR",
        "AnyRecordXCZR,XCZC,XCZA/SegmentsPlacedObjectXCZRXCZA/SubXCZA/BytesXCZA",
        "AnyRecordXCZR,XCZC,XCZA/ObjectCurrentZoneCell/SubXCZC/FormIDCurrentZoneCell",
        "AnyRecordXCZR,XCZC,XCZA/ObjectCurrentZoneCell/SubXCZA/BytesXCZA",
        "RecordREFR/ObjectPatrol/SubTNAM/FormIDTopic",
        // C85: NVNM's seven list counts at their Count positions
        "AnyRecordNVNM/SubNVNM/RepeatVertices/positionCount", "AnyRecordNVNM/SubNVNM/RepeatTriangles/positionCount",
        "AnyRecordNVNM/SubNVNM/RepeatEdgeLinks/positionCount", "AnyRecordNVNM/SubNVNM/RepeatDoorTriangles/positionCount",
        "AnyRecordNVNM/SubNVNM/RepeatCover/positionCount", "AnyRecordNVNM/SubNVNM/RepeatCoverTriangleMappings/positionCount",
        "AnyRecordNVNM/SubNVNM/RepeatWaypoints/positionCount",
        // C86: a navmesh spline's reflection blob and the FormID inside it
        "AnyRecordXNSE/SubXNSE", "Define/BytesData", "Define/BytesData/position", "Define/ReflectionFormLinksFormLinks/links",
        // C84: a value read at the place Mutagen's value positions give, and a count at its list's count
        "AnyRecordNVNM/SubNVNM/U32NavmeshVersion/position", "AnyRecordVMAD/SubVMAD/RepeatScripts/positionCount",
        "AnyRecordXCZR,XCZC,XCZA/ObjectCurrentZoneCell/SubXCZA/BytesXCZA/position",
        "RecordSFTR/SubFNAM/RepeatSurfacePatterns2/FormID./position",
    ];

    [Fact]
    public void PathsTheOfficialPluginsNeverUse_MatchWhatMutagenWrites()
    {
        var dir = Path.Combine(TestPathing.TempFolderPath, "HandReadLayoutSynthetic-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var mod = new StarfieldMod(ModKey.FromNameAndExtension("HandReadLayoutSynthetic.esp"), StarfieldRelease.Starfield);
            var target = mod.GetNextFormKey();
            AddTraps(mod, target);
            AddPerk(mod, target);
            AddObjectMods(mod, target);
            AddScripts(mod, target);
            AddHandReadLists(mod, target);
            AddRaceOverrides(mod, target);

            AddC84(mod, target);
            var path = new ModPath(mod.ModKey, Path.Combine(dir, mod.ModKey.FileName));
            mod.BeginWrite.ToPath(path).WithNoLoadOrder().NoModKeySync().Write();

            var result = HandReadLayoutFileTests.CheckPlugins(dir, [mod.ModKey.FileName], positions: HandReadLayoutFileTests.PositionsForAll);
            result.Errors.ShouldBeEmpty(string.Join(Environment.NewLine, result.Errors.Take(40)));
            Targets.Where(t => !result.Checked.ContainsKey(t)).ShouldBeEmpty();
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    private static void AddTraps(StarfieldMod mod, FormKey target)
    {
        var cell = new Cell(mod) { EditorID = "TrapCell" };
        APlacedTrap[] traps =
        [
            new PlacedArrow(mod), new PlacedBeam(mod), new PlacedFlame(mod), new PlacedCone(mod), new PlacedBarrier(mod),
            new PlacedMissile(mod), new PlacedTrap(mod),
        ];
        foreach (var trap in traps)
        {
            ((IFormLink<IProjectileGetter>)trap.GetType().GetProperty("Projectile")!.GetValue(trap)!).SetTo(target);
            cell.Temporary.Add(trap);
        }
        var hazard = new PlacedHazard(mod);
        hazard.Hazard.SetTo(target);
        cell.Temporary.Add(hazard);
        mod.Cells.Add(new CellBlock
        {
            BlockNumber = 0,
            GroupType = GroupTypeEnum.InteriorCellBlock,
            SubBlocks = { new CellSubBlock { BlockNumber = 0, GroupType = GroupTypeEnum.InteriorCellSubBlock, Cells = { cell } } },
        });
    }

    private static void AddPerk(StarfieldMod mod, FormKey target)
    {
        var rank = new PerkRank();
        var modifyActorValue = new PerkEntryPointModifyActorValue
        {
            Modification = PerkEntryPointModifyActorValue.ModificationType.SetToAVMult,
            Value = 2.5f,
        };
        modifyActorValue.ActorValue.SetTo(target);
        rank.Effects.AddRange(new APerkEffect[]
        {
            new PerkEntryPointAddRangeToValue { From = 1, To = 4 },
            modifyActorValue,
            new PerkEntryPointAbsoluteValue { Negative = false },
            new PerkEntryPointAbsoluteValue { Negative = true },
            new PerkEntryPointSelectText { Text = "Choose" },
            new PerkEntryPointModifyValues
            {
                Modification = PerkEntryPointModifyValue.ModificationType.Multiply,
                Value = 0.5f,
                Value2 = 1.5f,
            },
        });
        var perk = new Perk(mod) { EditorID = "LayoutPerk" };
        perk.Ranks.Add(rank);
        mod.Perks.Add(perk);
    }

    private static void AddObjectMods(StarfieldMod mod, FormKey target)
    {
        // A Container_InstanceData mod is read as an UnknownObjectModification too (official has no container case). No
        // string property: official writes one 25 bytes long, and reads its value as the span's type name (no plugin
        // holds a string property).
        var unknown = new UnknownObjectModification(mod)
        {
            EditorID = "LayoutUnknownMod",
            ObjectModificationTargetName = "Container_InstanceData",
        };
        unknown.Properties.Add(new ObjectModIntProperty<AObjectModification.NoneProperty>
        {
            Property = (AObjectModification.NoneProperty)3,
            Value = 5,
            Value2 = 6,
            Step = 1,
        });
        unknown.AttachPoint.SetTo(target);
        mod.ObjectModifications.Add(unknown);
    }

    private static void AddHandReadLists(StarfieldMod mod, FormKey target)
    {
        var topic = new PackageDataTopic { TPIC = new byte[] { 1, 2, 3, 4 } };
        var reference = new TopicReference();
        reference.Reference.SetTo(target);
        topic.Topics.Add(reference);
        topic.Topics.Add(new TopicReferenceSubtype { Subtype = new RecordType("ABCD") });
        // The topic input alone: with one, official's reader loses the other inputs' names and flags (no plugin holds a
        // topic input). Not here either: a target input whose condition has text parameters (CIS1, CIS2 in its value
        // block), which official's reader can't read back (no plugin holds one).
        var package = new Package(mod) { EditorID = "LayoutPackage" };
        package.Data[0] = topic;
        mod.Packages.Add(package);

        mod.InstanceNamingRules.Add(new InstanceNamingRules(mod) { EditorID = "LayoutRulesNone", Rules = new NoInstanceNamingRules() });
        mod.InstanceNamingRules.Add(new InstanceNamingRules(mod) { EditorID = "LayoutRulesContainer", Rules = new ContainerInstanceNamingRules() });
        mod.InstanceNamingRules.Add(new InstanceNamingRules(mod) { EditorID = "LayoutRulesFlora", Rules = new FloraInstanceNamingRules() });
        mod.InstanceNamingRules.Add(new InstanceNamingRules(mod) { EditorID = "LayoutRulesFurniture", Rules = new FurnitureInstanceNamingRules() });

        // NVMI's tail both ways: with Unknown3 and a cell in PathingCell, without Unknown3 and a grid in PathingCell; and an
        // NVMI that ends after its linked doors
        var mapInfo = new NavigationMapInfo
        {
            Data = new byte[20],
            Unknown3 = new NavigationMapInfoUnknown3 { Unknown1 = new P3Float(1, 2, 3), Unknown2 = new P3Float(4, 5, 6) },
            PathingCell = new NavmeshPathingCell { Unknown1 = 5 },
            Unknown5 = 2,
            Unknown = new byte[4],
        };
        mapInfo.Unknown3.Unknown3.Add(new P3Int16(1, 2, 3));
        mapInfo.Unknown3.Unknown4.Add(new P3Float(7, 8, 9));
        mapInfo.PathingCell.ParentCell.SetTo(target);
        var entry = new NavigationMapInfoUnknown2 { Unknown1 = 1, Unknown4 = new P3Float(1, 1, 1), Unknown7 = 7 };
        entry.Unknown2.SetTo(target);
        mapInfo.Unknown2.Add(entry);
        var gridInfo = new NavigationMapInfo
        {
            Data = new byte[20],
            PathingCell = new NavmeshPathingCell { Unknown1 = 6, Grid = new P2Int16(3, -4) },
            Unknown5 = 1,
            Unknown = new byte[4],
        };
        gridInfo.PathingCell.ParentWorld.SetTo(target);
        var navi = new NavigationMeshInfoMap(mod) { EditorID = "LayoutNavi" };
        navi.MapInfos.Add(mapInfo);
        navi.MapInfos.Add(gridInfo);
        navi.MapInfos.Add(new NavigationMapInfo { Data = new byte[20], Versioning = NavigationMapInfo.VersioningBreaks.Break0 });
        mod.NavigationMeshInfoMaps.Add(navi);

        // type 11 twice: nothing after it, whether another item follows or not
        var volumes = new VolumesComponent
        {
            Items =
            [
                new VolumesComponentItem { Ender = new VolumesUnknownEnderEmpty() },
                new VolumesComponentItem { Ender = new VolumesUnknownEnderEmpty() },
            ],
        };
        var stat = new Static(mod) { EditorID = "LayoutVolumes" };
        stat.Components.Add(volumes);
        mod.Statics.Add(stat);
    }

    // C84: NVNM (a worldspace parent at form version 493, a cell parent below it), SFTR's two grids, and a placed object
    // with XTRV, water current references (with and without XCZA), a current zone cell and a patrol with its TNAM; another
    // whose current zone cell is an XCZA alone
    private static void AddC84(StarfieldMod mod, FormKey target)
    {
        NavmeshGeometry Geometry(ANavmeshParent parent, int vertexUnknown)
        {
            var geometry = new NavmeshGeometry { Parent = parent, GridSize = 2, GridMaxDistance = new P2Float(1.5f, 2.5f), CrcHash = 12, Unknown3 = 3 };
            geometry.Vertices.Add(new NavmeshVertex { Point = new P3Float(1, 2, 3), Unknown = vertexUnknown });
            geometry.Vertices.Add(new NavmeshVertex { Point = new P3Float(4, 5, 6), Unknown = vertexUnknown });
            geometry.Triangles.Add(new NavmeshTriangle { Vertices = new P3Int16(0, 1, 0), EdgeLink_0_1 = -1, Height = 2, Unknown = 3, Flags = NavmeshTriangle.Flag.Door, CoverFlags = 5 });
            var edge = new EdgeLink { Unknown = 3, TriangleIndex = 1, Unknown2 = 2 };
            edge.Mesh.SetTo(target);
            geometry.EdgeLinks.Add(edge);
            var door = new DoorTriangle { TriangleBeforeDoor = 0, Unknown = 9 };
            door.Door.SetTo(target);
            geometry.DoorTriangles.Add(door);
            geometry.Cover.Add(new NavmeshCover { Vertex1 = 0, Vertex2 = 1, Data = 0x0102_0304_0506_0708 });
            geometry.CoverTriangleMappings.Add(new NavmeshCoverTriangleMap { TriangleEdge = 0, Cover = 0 });
            geometry.Waypoints.Add(new NavmeshWaypoint { Location = new P3Float(7, 8, 9), TriangleIndex = 0, Unknown = 4 });
            // GridSize x GridSize arrays, as the game reads them
            for (int i = 0; i < 4; i++)
            {
                var grid = new NavmeshGridArray();
                if (i != 2) grid.GridCell.AddRange([(short)(i + 1), 2, 3]);
                geometry.GridArrays.Add(grid);
            }
            return geometry;
        }
        var world = new WorldspaceNavmeshParent { Coordinates = new P2Int16(3, -4) };
        world.Parent.SetTo(target);
        var cellParent = new CellNavmeshParent();
        cellParent.Parent.SetTo(target);
        mod.Statics.Add(new Static(mod) { EditorID = "LayoutNavmeshWorld", FormVersion = 556, NavmeshGeometry = Geometry(world, 1) });
        mod.Statics.Add(new Static(mod) { EditorID = "LayoutNavmeshCell", FormVersion = 400, NavmeshGeometry = Geometry(cellParent, 0) });

        var patterns = Enumerable.Range(0, 65536).Select(i => (IFormLinkGetter<ISurfacePatternGetter>)(i % 7 == 0 ? new FormLink<ISurfacePatternGetter>(target) : new FormLink<ISurfacePatternGetter>())).ToArray();
        mod.SurfaceTrees.Add(new SurfaceTree(mod)
        {
            EditorID = "LayoutSurfaceTree",
            SurfacePatterns = patterns,
            GNAM = Enumerable.Range(0, 65536).Select(i => (byte)i).ToArray(),
            SurfacePatterns2 = Enumerable.Reverse(patterns).ToArray(),
            GNAM2 = new byte[65536],
        });

        var cell = new Cell(mod) { EditorID = "LayoutPlacedCell" };
        var placed = new PlacedObject(mod) { EditorID = "LayoutPlaced", XTRV = new XTRV { Unknown = new byte[] { 1, 2, 3, 4, 5 } } };
        placed.XTRV.Traversal.SetTo(target);
        var current = new PlacedObjectXCZRXCZA { XCZA = new byte[] { 9, 8, 7, 6 } };
        current.XCZR.SetTo(target);
        var plain = new PlacedObjectXCZRXCZA();
        plain.XCZR.SetTo(target);
        placed.PlacedObjectXCZRXCZA.AddRange([current, plain]);
        placed.CurrentZoneCell = new PlacedObjectCurrentZoneCell { XCZA = new byte[] { 5, 5, 5, 5 } };
        placed.CurrentZoneCell.CurrentZoneCell.SetTo(target);
        var topic = new TopicReference();
        topic.Reference.SetTo(target);
        placed.Patrol = new Patrol { IdleTime = 2, Topics = { topic } };
        placed.Patrol.Idle.SetTo(target);
        placed.Patrol.Topic.SetTo(target);
        // C86: a navmesh spline's reflection blob (Starfield.esm's 3E8CA3), its one FormID rewritten to target
        placed.XNSE = new Reflection { Data = Convert.FromHexString(PlacedObjectXnse) };
        placed.XNSE.FormLinks.Add(new FormLink<IStarfieldMajorRecordGetter>(target));
        cell.Temporary.Add(placed);
        cell.Temporary.Add(new PlacedObject(mod)
        {
            EditorID = "LayoutPlacedZoneBytes",
            CurrentZoneCell = new PlacedObjectCurrentZoneCell { XCZA = new byte[] { 1, 1, 1, 1 } },
        });
        mod.Cells.Add(new CellBlock
        {
            BlockNumber = 1,
            GroupType = GroupTypeEnum.InteriorCellBlock,
            SubBlocks = { new CellSubBlock { BlockNumber = 1, GroupType = GroupTypeEnum.InteriorCellSubBlock, Cells = { cell } } },
        });
    }

    // (3E8CA3:Starfield.esm) REFR XNSE: a navmesh spline chunk whose reference (3E8CA2:Starfield.esm) is a plain UInt32
    // (the clean base's ReflectionDataTests.PlacedObjectXnse)
    private const string PlacedObjectXnse = "4245544808000000040000000700000053545254860000004E61764D65736853706C696E654578747261446174613A3A4368756E6B44617461005265666572656E636573004E61764D65736841726561466C61670053706C696E65436F6C6F725F5061636B6564004E61764D65736853706C696E654578747261446174613A3A4368756E6B446174615265660053706C696E655369646500526566494400545950450400000002000000434C4153300000000000000000000000000003002200000003FFFFFF000010002D00000002FFFFFF100002003D0000000DFFFFFF14000400434C4153240000005000000000000000000002007500000002FFFFFF00000100800000000DFFFFFF040004004F424A5415000000000000000B00507265666572506174680042332D004C4953541400000050000000010000000600537461727400A28C3E00";

    private static void AddRaceOverrides(StarfieldMod mod, FormKey target)
    {
        var general = new NpcRaceOverrideGeneral
        {
            WED0 = new SoundReference { Start = Guid.Parse("01020304-0506-0708-090a-0b0c0d0e0f10") },
            UnknownInt16 = 3,
            ActiveOverrides = (NpcRaceOverrideGeneral.ActiveOverride)0x41,
        };
        general.ImpactMaterialType.SetTo(target);
        var npc = new Npc(mod)
        {
            EditorID = "LayoutRaceOverrides",
            ONA2 = new NpcRaceOverride
            {
                // a Size byte no Size names, as UC_NA_CL_TolimanScene_Friend (00697A:Starfield.esm) holds
                Size = new NpcRaceOverrideSize { Size = (Size)0xFF },
                Unknown2 = new NpcRaceOverrideUnknown2 { Unknown = 2.5f },
                Flag = new NpcRaceOverrideFlag { RaceDataFlags = (Race.Flag)0x8000_0000_0000_0001, OverrideActive = Race.Flag.Playable },
                General = general,
            },
        };
        mod.Npcs.Add(npc);
    }

    private static void AddScripts(StarfieldMod mod, FormKey target)
    {
        var obj = new ScriptObjectProperty { Name = "Target", Alias = 3 };
        obj.Object.SetTo(target);
        var bools = new ScriptBoolListProperty { Name = "Switches" };
        bools.Data.AddRange([true, false, true]);
        var activator = new Mutagen.Bethesda.Starfield.Activator(mod)
        {
            EditorID = "LayoutActivator",
            VirtualMachineAdapter = new VirtualMachineAdapter
            {
                ObjectFormat = 1,
                Scripts =
                {
                    new ScriptEntry { Name = "LayoutScript", Properties = { obj, bools } },
                },
            },
        };
        mod.Activators.Add(activator);
    }
}
