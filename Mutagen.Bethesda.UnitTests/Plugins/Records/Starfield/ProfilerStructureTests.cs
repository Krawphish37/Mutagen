using System.Buffers.Binary;
using System.Text;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Binary.Headers;
using Mutagen.Bethesda.Plugins.Meta;
using Mutagen.Bethesda.Starfield;
using Noggog;
using Shouldly;
using Xunit;
using static Mutagen.Bethesda.UnitTests.Plugins.Records.Starfield.StarfieldTestRecords;

namespace Mutagen.Bethesda.UnitTests.Plugins.Records.Starfield;

// Structures the game's loaders read in a way Mutagen's definitions didn't have, and that few or no plugins in the Data
// folder exercise (so round trips of real plugins can't show them). Each test reads bytes laid out as the game reads
// them, with both readers where the overlay can, and writes them back.
public class ProfilerStructureTests
{
    private const string Acbs = "080100000F0006000000000023003E6F";

    private static byte[] Str(string text) => Encoding.ASCII.GetBytes(text + "\0");

    private static byte[] Floats(params float[] values) => values.SelectMany(BitConverter.GetBytes).ToArray();

    // A record as StarfieldTestRecords makes it, at another form version (the uint16 at offset 20 of its header)
    private static byte[] AtVersion(byte[] record, ushort version)
    {
        BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(20), version);
        return record;
    }

    private static MajorRecordFrame Written<T>(T record, Action<T, Mutagen.Bethesda.Plugins.Binary.Streams.MutagenWriter> write) =>
        GameConstants.Starfield.MajorRecord(Write(w => write(record, w)));

    private static string[] Sigs(MajorRecordFrame record) => record.EnumerateSubrecords().Select(s => s.RecordType.Type).ToArray();

    // ---- Attack data (ATKD): the attack reader (+D9E560) doubles HitCone below form version 0x174 and
    // ActionPointsMult below 0x119, and takes StrikeAngle from the file only from 0x174 (below it, the attack angle,
    // unless the attack rotates). Every ATKD in Data is at form version 581 or 582.

    private static byte[] Atkd(uint flags, float attackAngle, float hitCone, float actionPoints, float? strikeAngle)
    {
        var bytes = Floats(1f, 1f).Concat(new byte[4]).Concat(BitConverter.GetBytes(flags))
            .Concat(Floats(attackAngle, hitCone)).Concat(new byte[4]).Concat(Floats(0f, 0f, actionPoints)).Concat(new byte[4]);
        if (strikeAngle is { } s) bytes = bytes.Concat(Floats(s));
        return bytes.ToArray();
    }

    private static byte[] NpcWithAttack(byte[] atkd, ushort version) =>
        AtVersion(Record("NPC_", Subrecord("ACBS", Acbs), Subrecord("ATKD", atkd), Subrecord("ATKE", Str("attackStart"))), version);

    [Fact]
    public void AttackData_CurrentFormVersion_AsStored()
    {
        var atkd = Atkd(0, 30f, 20f, 0.5f, 45f);
        var bytes = NpcWithAttack(atkd, 555);
        foreach (var npc in ReadBoth<INpcGetter>(bytes, f => Npc.CreateFromBinary(f), (s, p) => NpcBinaryOverlay.NpcFactory(s, p)))
        {
            var data = npc.Attacks.ShouldHaveSingleItem().AttackData;
            data.AttackAngle.ShouldBe(30f);
            data.HitCone.ShouldBe(20f);
            data.ActionPointsMult.ShouldBe(0.5f);
            data.StrikeAngle.ShouldBe(45f);
            Written(npc, (n, w) => n.WriteToBinary(w)).FindSubrecord(new RecordType("ATKD")).Content.ToArray().ShouldBe(atkd);
        }
    }

    // Below 0x174 the file has no strike angle (44 bytes) and half the hit cone. (The overlay reads ATKD at its current
    // size only, as every fixed-size struct, so the short form is read by the full reader.)
    [Fact]
    public void AttackData_Below0x174_HitConeDoubled_StrikeAngleFromAttackAngle()
    {
        var atkd = Atkd(0, 30f, 20f, 0.5f, null);
        atkd.Length.ShouldBe(44);
        var npc = Npc.CreateFromBinary(new Mutagen.Bethesda.Plugins.Binary.Streams.MutagenFrame(
            new Mutagen.Bethesda.Plugins.Binary.Streams.MutagenMemoryReadStream(NpcWithAttack(atkd, 0x150), Meta())));
        var data = npc.Attacks.ShouldHaveSingleItem().AttackData;
        data.HitCone.ShouldBe(40f);
        data.ActionPointsMult.ShouldBe(0.5f); // whole from 0x119
        data.StrikeAngle.ShouldBe(30f);
        npc.Attacks[0].AttackEvent.ShouldBe("attackStart");
        // Written back at its own form version: the same 44 bytes
        Written<INpcGetter>(npc, (n, w) => n.WriteToBinary(w)).FindSubrecord(new RecordType("ATKD")).Content.ToArray().ShouldBe(atkd);
    }

    [Fact]
    public void AttackData_Below0x119_ActionPointsDoubled_RotatingAttackHasNoStrikeAngle()
    {
        var atkd = Atkd((uint)AttackData.Flag.RotatingAttack, 30f, 20f, 0.5f, null);
        var npc = Npc.CreateFromBinary(new Mutagen.Bethesda.Plugins.Binary.Streams.MutagenFrame(
            new Mutagen.Bethesda.Plugins.Binary.Streams.MutagenMemoryReadStream(NpcWithAttack(atkd, 0x100), Meta())));
        var data = npc.Attacks.ShouldHaveSingleItem().AttackData;
        data.HitCone.ShouldBe(40f);
        data.ActionPointsMult.ShouldBe(1f);
        data.StrikeAngle.ShouldBe(0f);
        Written<INpcGetter>(npc, (n, w) => n.WriteToBinary(w)).FindSubrecord(new RecordType("ATKD")).Content.ToArray().ShouldBe(atkd);
    }

    // ---- An effect's area (EFIT +4): a whole number at form version 221 and below, a float above

    private static byte[] Efit(float magnitude, byte[] area, int duration) =>
        Floats(magnitude).Concat(area).Concat(BitConverter.GetBytes(duration)).ToArray();

    [Fact]
    public void EffectArea_AtOrBelow221_IsAWholeNumber()
    {
        var efit = Efit(2f, BitConverter.GetBytes(15), 30);
        var bytes = AtVersion(Record("ENCH", Subrecord("EFID", "34120000"), Subrecord("EFIT", efit)), 221);
        foreach (var ench in ReadBoth<IObjectEffectGetter>(bytes, f => ObjectEffect.CreateFromBinary(f), (s, p) => ObjectEffectBinaryOverlay.ObjectEffectFactory(s, p)))
        {
            var data = ench.Effects.ShouldHaveSingleItem().Data.ShouldNotBeNull();
            data.Magnitude.ShouldBe(2f);
            data.Area.ShouldBe(15f);
            data.Duration.ShouldBe(30);
            Written(ench, (e, w) => e.WriteToBinary(w)).FindSubrecord(new RecordType("EFIT")).Content.ToArray().ShouldBe(efit);
        }
    }

    [Fact]
    public void EffectArea_Above221_IsAFloat()
    {
        var efit = Efit(2f, BitConverter.GetBytes(15.5f), 30);
        var bytes = AtVersion(Record("ENCH", Subrecord("EFID", "34120000"), Subrecord("EFIT", efit)), 222);
        foreach (var ench in ReadBoth<IObjectEffectGetter>(bytes, f => ObjectEffect.CreateFromBinary(f), (s, p) => ObjectEffectBinaryOverlay.ObjectEffectFactory(s, p)))
        {
            ench.Effects.ShouldHaveSingleItem().Data.ShouldNotBeNull().Area.ShouldBe(15.5f);
            Written(ench, (e, w) => e.WriteToBinary(w)).FindSubrecord(new RecordType("EFIT")).Content.ToArray().ShouldBe(efit);
        }
    }

    // ---- A magic effect's sound (ESSH): at 41 bytes the type is one byte and the sound follows it; at any other size
    // the type is the low byte of four (+4F7050). Mutagen had the three extra bytes after the sound.

    [Fact]
    public void MagicEffectSound_44Bytes_TypeTakesFourBytes_WrittenAs41()
    {
        var sound = Enumerable.Range(1, 40).Select(i => (byte)i).ToArray();
        // The two forms' master index: this plugin's own
        sound[35] = 0;
        sound[39] = 0;
        var essh44 = new byte[] { 5, 0, 0, 0 }.Concat(sound).ToArray();
        var bytes = Record("MGEF", Subrecord("ESSH", essh44));
        foreach (var effect in ReadBoth<IMagicEffectGetter>(bytes, f => MagicEffect.CreateFromBinary(f), (s, p) => MagicEffectBinaryOverlay.MagicEffectFactory(s, p)))
        {
            var read = effect.Sounds.ShouldHaveSingleItem();
            read.Type.ShouldBe(MagicEffectSound.SoundType.OnHit);
            read.Sound.StartEvent.ShouldBe(new Guid(sound.AsSpan(0, 16)));
            read.Sound.EventForm.FormKey.ID.ShouldBe(BinaryPrimitives.ReadUInt32LittleEndian(sound.AsSpan(36)) & 0xFFFFFF);
            var essh = Written(effect, (e, w) => e.WriteToBinary(w)).FindSubrecord(new RecordType("ESSH")).Content.ToArray();
            essh.ShouldBe(new byte[] { 5 }.Concat(sound).ToArray());
        }
    }

    // ---- FURN NAM1: 8 bytes, the form at +4 (the furniture sub-loader +A5C3C0 reads 4 bytes it never uses first)

    [Fact]
    public void Furniture_AssociatedForm_IsAfterFourUnusedBytes()
    {
        var nam1 = Hex("00000000 34120000");
        var bytes = Record("FURN", Subrecord("NAM1", nam1));
        foreach (var furn in ReadBoth<IFurnitureGetter>(bytes, f => Furniture.CreateFromBinary(f), (s, p) => FurnitureBinaryOverlay.FurnitureFactory(s, p)))
        {
            furn.AssociatedForm.ShouldNotBeNull().Form.FormKey.ID.ShouldBe(0x1234u);
            Written(furn, (f, w) => f.WriteToBinary(w)).FindSubrecord(new RecordType("NAM1")).Content.ToArray().ShouldBe(nam1);
        }
    }

    [Fact]
    public void Furniture_NewAssociatedForm_WritesEightBytes_NoneWhenNull()
    {
        var furn = new Furniture(new FormKey(TestModKey, 0x800), StarfieldRelease.Starfield);
        Sigs(Written<IFurnitureGetter>(furn, (f, w) => f.WriteToBinary(w))).ShouldNotContain("NAM1");
        furn.AssociatedForm = new FurnitureAssociatedForm();
        furn.AssociatedForm.Form.SetTo(new FormKey(TestModKey, 0x900));
        Written<IFurnitureGetter>(furn, (f, w) => f.WriteToBinary(w)).FindSubrecord(new RecordType("NAM1")).Content.ToArray()
            .ShouldBe(Hex("00000000 00090000"));
    }

    // ---- MUST SNAM: a null entry starts the next of up to five track groups (loader +BD9780)

    [Fact]
    public void MusicTrack_TrackGroups_SplitAtNullEntries()
    {
        var track = new MusicTrack(new FormKey(TestModKey, 0x800), StarfieldRelease.Starfield);
        track.Tracks = new();
        track.Tracks.Add(new FormKey(TestModKey, 0x1));
        track.Tracks.Add(new FormKey(TestModKey, 0x2));
        track.Tracks.Add(FormKey.Null);
        track.Tracks.Add(new FormKey(TestModKey, 0x3));
        var groups = track.TrackGroups;
        groups.Count.ShouldBe(2);
        groups[0].Select(l => l.FormKey.ID).ShouldBe(new uint[] { 1, 2 });
        groups[1].Select(l => l.FormKey.ID).ShouldBe(new uint[] { 3 });
        MusicTrack.MaxTrackGroups.ShouldBe(5);
    }

    // ---- BIOM terrain masks: the game's own name table reads Base, Flow, FlatOuter, FlatInner, Talus, Solid, Path

    [Fact]
    public void Biome_TerrainMask_FlowIsOne_SolidIsFive()
    {
        ((int)Biome.TerrainMask.Base).ShouldBe(0);
        ((int)Biome.TerrainMask.Flow).ShouldBe(1);
        ((int)Biome.TerrainMask.Solid).ShouldBe(5);
        ((int)Biome.TerrainMask.Path).ShouldBe(6);
    }

    // ---- ARMO/ARMA models: the game takes a model's flags from MO2F ... MO7F; XFLG is editor data. The alternate
    // skeleton (MOD6/MOD7) is a model of its own with MO6T/MO7T and MO6F/MO7F (ARMA loader +A77370).

    [Fact]
    public void ArmorAddon_ModelFlagsFromMOxF_AltSkeletonIsAModel()
    {
        var bytes = Record("ARMA",
            Subrecord("DNAM", new byte[13]),
            Subrecord("MOD2", Str("male.nif")),
            Subrecord("XFLG", "01"),
            Subrecord("MO2F", "02"),
            Subrecord("MOD6", Str("alt.hkx")),
            Subrecord("MO6T", "0102030405060708"),
            Subrecord("MO6F", "04"));
        foreach (var arma in ReadBoth<IArmorAddonGetter>(bytes, f => ArmorAddon.CreateFromBinary(f), (s, p) => ArmorAddonBinaryOverlay.ArmorAddonFactory(s, p)))
        {
            var male = arma.WorldModel.ShouldNotBeNull().Male.ShouldNotBeNull();
            male.File!.GivenPath.ShouldBe("male.nif");
            ((byte)male.Flags!.Value).ShouldBe((byte)2);
            ((byte)male.EditorFlags!.Value).ShouldBe((byte)1);
            var alt = arma.AltSkeleton.ShouldNotBeNull().Male.ShouldNotBeNull();
            alt.File!.GivenPath.ShouldBe("alt.hkx");
            alt.TextureFileHashes!.Value.ToArray().ShouldBe(Hex("0102030405060708"));
            ((byte)alt.Flags!.Value).ShouldBe((byte)4);
            var written = Written(arma, (a, w) => a.WriteToBinary(w));
            var sigs = Sigs(written);
            sigs.Where(s => s is "MOD2" or "XFLG" or "MO2F" or "MOD6" or "MO6T" or "MO6F").ShouldBe(new[] { "MOD2", "XFLG", "MO2F", "MOD6", "MO6T", "MO6F" });
            written.FindSubrecord(new RecordType("MO2F")).Content.ToArray().ShouldBe(Hex("02"));
            written.FindSubrecord(new RecordType("MO6F")).Content.ToArray().ShouldBe(Hex("04"));
        }
    }

    // ---- Subrecords the game's loaders read that no plugin in Data has: a sample, written and read back

    [Fact]
    public void Cell_GravityScale_XSCL()
    {
        var cell = new Cell(new FormKey(TestModKey, 0x800), StarfieldRelease.Starfield) { GravityScale = 1.5f };
        var written = Written<ICellGetter>(cell, (c, w) => c.WriteToBinary(w));
        written.FindSubrecord(new RecordType("XSCL")).Content.ToArray().ShouldBe(BitConverter.GetBytes(1.5f));
        foreach (var read in ReadBoth<ICellGetter>(written.HeaderAndContentData.ToArray(), f => Cell.CreateFromBinary(f), (s, p) => CellBinaryOverlay.CellFactory(s, p)))
        {
            read.GravityScale.ShouldBe(1.5f);
        }
    }

    [Fact]
    public void Weapon_ActorValueModifiers_AVMG()
    {
        var weapon = new Weapon(new FormKey(TestModKey, 0x800), StarfieldRelease.Starfield);
        var modifier = new ActorValueModifier { Value = 7 };
        modifier.ActorValue.SetTo(new FormKey(TestModKey, 0x111));
        modifier.CurveTable.SetTo(new FormKey(TestModKey, 0x222));
        weapon.ActorValueModifiers = new() { modifier };
        var written = Written<IWeaponGetter>(weapon, (x, w) => x.WriteToBinary(w));
        Sigs(written).ShouldContain("AVMG");
        foreach (var read in ReadBoth<IWeaponGetter>(written.HeaderAndContentData.ToArray(), f => Weapon.CreateFromBinary(f), (s, p) => WeaponBinaryOverlay.WeaponFactory(s, p)))
        {
            var one = read.ActorValueModifiers.ShouldNotBeNull().ShouldHaveSingleItem();
            one.ActorValue.FormKey.ID.ShouldBe(0x111u);
            one.Value.ShouldBe(7u);
            one.CurveTable.FormKey.ID.ShouldBe(0x222u);
        }
    }

    [Fact]
    public void PlacedObject_PackageStartLocation_XPSL()
    {
        var refr = new PlacedObject(new FormKey(TestModKey, 0x800), StarfieldRelease.Starfield);
        refr.PackageStartLocation = new PackageStartLocation { Position = new P3Float(1, 2, 3), RotationZ = 0.5f };
        refr.PackageStartLocation.Location.SetTo(new FormKey(TestModKey, 0x111));
        var written = Written<IPlacedObjectGetter>(refr, (x, w) => x.WriteToBinary(w));
        written.FindSubrecord(new RecordType("XPSL")).ContentLength.ShouldBe(20);
        foreach (var read in ReadBoth<IPlacedObjectGetter>(written.HeaderAndContentData.ToArray(), f => PlacedObject.CreateFromBinary(f), (s, p) => PlacedObjectBinaryOverlay.PlacedObjectFactory(s, p)))
        {
            var start = read.PackageStartLocation.ShouldNotBeNull();
            start.Location.FormKey.ID.ShouldBe(0x111u);
            start.Position.ShouldBe(new P3Float(1, 2, 3));
            start.RotationZ.ShouldBe(0.5f);
        }
    }

    [Fact]
    public void Npc_PowerArmorStand_PFRN_And_LeveledNpc_RequiredBiome_LLRB()
    {
        var npc = new Npc(new FormKey(TestModKey, 0x800), StarfieldRelease.Starfield);
        npc.PowerArmorStand.SetTo(new FormKey(TestModKey, 0x111));
        var written = Written<INpcGetter>(npc, (x, w) => x.WriteToBinary(w));
        written.FindSubrecord(new RecordType("PFRN")).Content.ToArray().ShouldBe(Hex("11010000"));
        foreach (var read in ReadBoth<INpcGetter>(written.HeaderAndContentData.ToArray(), f => Npc.CreateFromBinary(f), (s, p) => NpcBinaryOverlay.NpcFactory(s, p)))
        {
            read.PowerArmorStand.FormKey.ID.ShouldBe(0x111u);
        }

        var list = new LeveledNpc(new FormKey(TestModKey, 0x801), StarfieldRelease.Starfield);
        list.RequiredBiome.SetTo(new FormKey(TestModKey, 0x222));
        list.EpicLootChance.SetTo(new FormKey(TestModKey, 0x333));
        var writtenList = Written<ILeveledNpcGetter>(list, (x, w) => x.WriteToBinary(w));
        writtenList.FindSubrecord(new RecordType("LLRB")).Content.ToArray().ShouldBe(Hex("22020000"));
        foreach (var read in ReadBoth<ILeveledNpcGetter>(writtenList.HeaderAndContentData.ToArray(), f => LeveledNpc.CreateFromBinary(f), (s, p) => LeveledNpcBinaryOverlay.LeveledNpcFactory(s, p)))
        {
            read.RequiredBiome.FormKey.ID.ShouldBe(0x222u);
            read.EpicLootChance.FormKey.ID.ShouldBe(0x333u);
        }
    }
}
