using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using Loqui;
using Loqui.Internal;
using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Mutagen.Bethesda.Plugins.Cache;
using Mutagen.Bethesda.Plugins.Cache.Internals;
using Mutagen.Bethesda.Plugins.Internals;
using Noggog;
using Constants = Mutagen.Bethesda.Plugins.Internals.Constants;

namespace Mutagen.Bethesda.Plugins.Records;

/// <summary>
/// Partial forms (C58/W7): a record whose header has the Partial Form flag (0x4000) holds only some of its fields, and stands
/// for a record that a plugin before it has. Its use is what stands below it: the objects of a cell, the lines of a topic. Only
/// some record types can be partial forms: those marked partialForm="true" in Mutagen's XML (IsPartialFormable on their
/// registration). In Fallout 4 and Starfield: Cell, DialogTopic, Location, Quest and Worldspace; in Skyrim: Cell. No other
/// type's records have the flag in any plugin seen.<br/>
/// What Fallout 4 and Starfield take from the record itself, by their code:
/// <list type="bullet">
/// <item>Cell, DialogTopic, Quest: nothing. The version before it stays as it is, whatever fields the partial form holds. But an
/// outdoor cell in a master file must keep its Grid (XCLC): Fallout 4 finds the cell by it, and without it the objects below are
/// never loaded;</item>
/// <item>Worldspace: ObjectBoundsMin and ObjectBoundsMax, and these can only make the area larger. Nothing else;</item>
/// <item>Location: every field it holds. The entries of its lists of special references and unique NPCs (in Starfield of unique base
/// forms too) are added to those the game has already, and those it removes are taken out;</item>
/// <item>the header's flags: from none of them.</item>
/// </list>
/// So a value that is set on a partial cell, topic or quest never reaches the game. To change such a record, override the last
/// version of it that isn't a partial form. (Skyrim's code isn't known.) An override of a record nested in one, made through its
/// context, takes that version along by itself.<br/>
/// Mutagen reads a partial form as it is written: a field it doesn't hold is absent, or its default. These tell which
/// fields a record's bytes held, and lay it over an earlier version (<see cref="MergeOnto"/>).<br/>
/// A partial form is written with only what it holds, too: a field its bytes didn't have, and that has its default value, is
/// left out. So a field can't be set to its default on such a record (a Fallout 4 topic's priority to 50).
/// </summary>
public static class PartialFormMixIn
{
    /// <summary>
    /// The record header flag that marks a partial form (bit 14)
    /// </summary>
    public const int PartialFormFlag = Constants.PartialFormFlag;

    private static readonly ConcurrentDictionary<Type, bool> Formable = new();

    /// <summary>
    /// Whether records of a type can be partial forms: its XML marks it partialForm="true" (its registration's
    /// IsPartialFormable). On other types the 0x4000 header flag means something else, or nothing.
    /// </summary>
    /// <param name="recordType">A major record class or interface</param>
    public static bool CanBePartialForm(Type recordType)
    {
        return Formable.GetOrAdd(recordType, static t =>
            LoquiRegistration.TryGetRegister(t, out var registration) && CanBePartialForm(registration));
    }

    /// <summary>
    /// Whether records of the record's type can be partial forms (see <see cref="CanBePartialForm(Type)"/>)
    /// </summary>
    public static bool CanBePartialForm(this IMajorRecordGetter record) => CanBePartialForm(record.Registration);

    [UnconditionalSuppressMessage("Trimming", "IL2075", Justification = "The record classes are registered with Loqui and their registrations' properties are public")]
    private static bool CanBePartialForm(ILoquiRegistration registration)
    {
        return Formable.GetOrAdd(registration.ClassType, static (_, r) =>
            r.GetType().GetProperty(Constants.PartialFormMember, BindingFlags.Static | BindingFlags.Public)
                ?.GetValue(null) is true, registration);
    }

    /// <summary>
    /// Whether the record is a partial form: its type can be one, and its header has the Partial Form flag (0x4000)
    /// </summary>
    public static bool IsPartialForm(this IMajorRecordGetter record)
    {
        return (record.MajorRecordFlagsRaw & PartialFormFlag) != 0 && record.CanBePartialForm();
    }

    /// <summary>
    /// The fields the record's bytes held: the index (in its type's FieldIndex enum, e.g. Location_FieldIndex) of each
    /// field Mutagen's reader read from one of the record's subrecords, in ascending order. A field that isn't listed
    /// had no subrecord: it reads as absent (null) or as its default. The header's values (flags, FormKey, versions)
    /// and the records of its child groups come from no subrecord of its own, so they are never listed.<br/>
    /// Known for:
    /// <list type="bullet">
    /// <item>a record from a binary overlay: worked out from its bytes, by the full import's reader, when asked;</item>
    /// <item>a record from a full import (or <see cref="Mutagen.Bethesda.Plugins.Binary.MajorRecordReader"/>) of a type
    /// that can be a partial form (<see cref="CanBePartialForm(Type)"/>): noted while it was read;</item>
    /// <item>a record made by <see cref="MergeOnto"/>.</item>
    /// </list>
    /// Not known for other records (other full-import types, records made or copied in code): false.<br/>
    /// A subrecord read into several fields of the record itself (a struct whose members are fields of the record, with
    /// a DataType marker) is listed by the reader's own report: the last of those fields it read. No type that can be a
    /// partial form has such a subrecord.
    /// </summary>
    /// <param name="record">The record</param>
    /// <param name="fieldIndices">The indices, when known</param>
    /// <returns>Whether the fields are known</returns>
    public static bool TryGetPresentFields(this IMajorRecordGetter record, [NotNullWhen(true)] out IReadOnlyList<int>? fieldIndices)
    {
        if (PresentFields.TryGet(record, out var found))
        {
            fieldIndices = found;
            return true;
        }
        if (record is PluginBinaryOverlay overlay && PresentFields.FromOverlay(overlay, record) is { } computed)
        {
            fieldIndices = computed;
            return true;
        }
        fieldIndices = null;
        return false;
    }

    /// <summary>
    /// A partial form laid over the version before it (<paramref name="baseVersion"/>).<br/>
    /// In Fallout 4 and Starfield the record as the game has it then, by the games' code (see <see cref="PartialFormMixIn"/>):
    /// <list type="bullet">
    /// <item>Cell, DialogTopic, Quest: the version before, whatever the partial form holds. The Creation Kit writes zeros into
    /// partial cells: 001E56:Fallout4.esm (DmndCitySurplus01New) is an interior, has no flags in SS2.esm, and stays an interior;</item>
    /// <item>Worldspace: the version before, with the bounds made larger where the partial form's reach further;</item>
    /// <item>Location: the version before, with each field the partial form's bytes hold in its place. But its special references and unique
    /// people (in Starfield the unique base forms too) are added to those there are, one for the same thing in its place, and what it removes is taken out;</item>
    /// <item>the header's values (flags, form version, version control): the version before's.</item>
    /// </list>
    /// In Skyrim, whose code isn't known, a cell with each field the partial form's bytes hold laid over it, and with the header's
    /// values of the partial form.<br/>
    /// Not merged is what isn't a field of the record's own: the records of its child groups (a cell's references, a quest's topics,
    /// ...), which are records of their own, and what belongs to the file a worldspace is in (OffsetData, CellSizeData, LargeReferences).
    /// They are the partial form's. The result's flags lose the Partial Form flag, as it is whole. A record that isn't a partial form
    /// is given back as a copy of itself.<br/>
    /// When the version before is a partial form too, merge it over its own base first: the merged record knows its
    /// fields (<see cref="TryGetPresentFields"/>).
    /// </summary>
    /// <param name="partialForm">The partial form (or any record)</param>
    /// <param name="baseVersion">The same record (FormKey and type) as the last plugin before the partial form's has it</param>
    /// <returns>A new record</returns>
    /// <exception cref="ArgumentException">The two aren't the same record</exception>
    /// <exception cref="InvalidOperationException">Which fields the partial form held isn't known, or in Skyrim the version before (see
    /// <see cref="TryGetPresentFields"/>)</exception>
    public static MajorRecord MergeOnto(this IMajorRecordGetter partialForm, IMajorRecordGetter baseVersion)
    {
        if (partialForm.FormKey != baseVersion.FormKey)
        {
            throw new ArgumentException($"A partial form is merged onto the same record: {partialForm.FormKey} is not {baseVersion.FormKey}");
        }
        if (partialForm.Registration.ClassType != baseVersion.Registration.ClassType)
        {
            throw new ArgumentException($"A partial form is merged onto the same record: {partialForm.FormKey} is a {partialForm.Registration.ClassType.Name}, its base a {baseVersion.Registration.ClassType.Name}");
        }
        var merged = partialForm.DeepCopy();
        if (!partialForm.IsPartialForm()) return merged;
        if (!partialForm.TryGetPresentFields(out var held))
        {
            throw new InvalidOperationException($"Which fields the partial form {partialForm.FormKey} holds isn't known: read it from its plugin (overlay or full import)");
        }
        // An override leaves the same behind: child records, and what belongs to the file the record is in
        var overrides = (OverrideMaskRegistrations.Get(partialForm.Registration.ClassType) as MajorRecord.TranslationMask)?.GetCrystal();
        bool IsNotMerged(int index) => overrides?.GetShouldTranslate((ushort)index) == false;
        if (merged is IPartialFormTarget)
        {
            TakeFields(merged, baseVersion, Enumerable.Range(0, partialForm.Registration.FieldCount).Where(i => !IsNotMerged(i)));
            var taken = merged is IPartialFormTaker taker ? taker.TakePartialForm(partialForm, held) : [];
            merged.MajorRecordFlagsRaw &= ~PartialFormFlag;
            if (baseVersion.TryGetPresentFields(out var before))
            {
                PresentFields.Remember(merged, before.Where(i => !IsNotMerged(i)).Concat(held.Where(IsNotMerged)).Concat(taken));
            }
            return merged;
        }
        if (!baseVersion.TryGetPresentFields(out var baseHeld))
        {
            throw new InvalidOperationException($"Which fields the base version of {baseVersion.FormKey} holds isn't known: read it from its plugin (overlay or full import), or merge it first when it is a partial form");
        }
        var heldSet = held.ToHashSet();
        var take = baseHeld.Where(i => !heldSet.Contains(i) && !IsNotMerged(i)).ToHashSet();
        if (take.Count > 0) TakeFields(merged, baseVersion, take);
        merged.MajorRecordFlagsRaw &= ~PartialFormFlag;
        PresentFields.Remember(merged, heldSet.Union(take));
        return merged;
    }

    /// <summary>Copies some of a record's fields, and no others</summary>
    internal static void TakeFields(IMajorRecord into, IMajorRecordGetter from, IEnumerable<int> fields)
    {
        var mask = new (bool On, TranslationCrystal? SubCrystal)[into.Registration.FieldCount];
        foreach (var index in fields) mask[index] = (true, null);
        ((IMajorRecordInternal)into).DeepCopyIn(from, errorMask: null, copyMask: new TranslationCrystal(mask));
    }

    /// <summary>
    /// The version of a record that goes along when a record nested in it is overridden: the winning one, or where that is a
    /// partial form, the last one that isn't. A partial form in the patch would hold nothing of the record; by Fallout 4's code
    /// the links of the full version are then read with the patch's list of masters, and in a plugin that isn't a master the
    /// objects under a partial outdoor cell land in another cell.<br/>
    /// For a type of which the game takes something from a partial form (<see cref="IPartialFormTaker"/>: a worldspace's bounds)
    /// a copy with what it took from those after that version, without the child records.
    /// </summary>
    internal static TMajor ResolveWhole<TMajor>(this ILinkCache linkCache, FormKey formKey)
        where TMajor : class, IMajorRecordGetter
    {
        var winner = linkCache.Resolve<TMajor>(formKey);
        if (!winner.IsPartialForm()) return winner;
        var partialForms = new Stack<TMajor>();
        foreach (var version in linkCache.ResolveAll<TMajor>(formKey))
        {
            if (version.IsPartialForm())
            {
                partialForms.Push(version);
                continue;
            }
            var classType = version.Registration.ClassType;
            if (!typeof(IPartialFormTaker).IsAssignableFrom(classType)) return version;
            var whole = version.DeepCopy(OverrideMaskRegistrations.Get(classType) as MajorRecord.TranslationMask);
            foreach (var partialForm in partialForms)
            {
                if (partialForm.TryGetPresentFields(out var held)) ((IPartialFormTaker)whole).TakePartialForm(partialForm, held);
            }
            return (TMajor)(IMajorRecordGetter)whole;
        }
        // No plugin at hand has more of it
        return winner;
    }
}

/// <summary>
/// A record type of a game whose code says what it takes from a partial form (Fallout 4 and Starfield):
/// nothing, unless the type is an <see cref="IPartialFormTaker"/>
/// </summary>
internal interface IPartialFormTarget
{
}

/// <summary>A record type of which the game takes something from a partial form</summary>
internal interface IPartialFormTaker : IPartialFormTarget
{
    /// <summary>Takes from a partial form of this record what the game takes from it</summary>
    /// <param name="partialForm">A record of this type</param>
    /// <param name="held">The fields its bytes held</param>
    /// <returns>The fields it was taken from</returns>
    IReadOnlyCollection<int> TakePartialForm(IMajorRecordGetter partialForm, IReadOnlyCollection<int> held);
}

/// <summary>The lists of a location to which the games add the entries of every plugin</summary>
internal static class PartialFormLists
{
    /// <summary>
    /// Adds a partial form's entries as the game's list gets them, which our records have in two parts (a master's own, and
    /// those added): an entry for the same thing takes the place of the one there (Starfield; Fallout 4 has it twice then, which says no more),
    /// any other goes behind
    /// </summary>
    /// <param name="list">The part the entries go to</param>
    /// <param name="otherPart">The other part</param>
    /// <param name="entries">The partial form's entries, made for this record</param>
    /// <param name="same">What two entries for the same thing have in common</param>
    public static ExtendedList<T>? Add<T, TKey>(ExtendedList<T>? list, ExtendedList<T>? otherPart, IEnumerable<T>? entries, Func<T, TKey> same)
        where TKey : notnull
    {
        if (entries == null) return list;
        list ??= new ExtendedList<T>();
        var places = new Dictionary<TKey, (ExtendedList<T> List, int Index)>();
        foreach (var part in new[] { otherPart, list })
        {
            for (int i = 0; i < part?.Count; i++) places.TryAdd(same(part[i]), (part, i));
        }
        foreach (var entry in entries)
        {
            var key = same(entry);
            if (places.TryGetValue(key, out var place))
            {
                place.List[place.Index] = entry;
                continue;
            }
            places.Add(key, (list, list.Count));
            list.Add(entry);
        }
        return list;
    }

    /// <summary>Takes out what a partial form removes: for each link the first entry with it, as the games do</summary>
    public static void Remove<T>(IEnumerable<IFormLinkGetter>? removed, Func<T, FormKey> link, params ExtendedList<T>?[] parts)
    {
        foreach (var item in removed ?? [])
        {
            foreach (var part in parts)
            {
                var index = part?.FindIndex(x => link(x) == item.FormKey) ?? -1;
                if (index < 0) continue;
                part!.RemoveAt(index);
                break;
            }
        }
    }
}
