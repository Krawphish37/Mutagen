using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Records;

namespace Mutagen.Bethesda.Starfield;

partial class Location : IPartialFormTaker
{
    [Flags]
    public enum MajorFlag
    {
        InteriorCellUseRefLocationForWorldMapPlayerMarker = 0x0800,
        PartialForm = 0x0000_4000,
        OffLimits = 0x0002_0000,
        CannotWait = 0x0008_0000,
        PublicArea = 0x0010_0000,
    }

    // By the game's code a partial location is read in full on top of the version before: 01295A:Starfield.esm (CityNewAtlantisLocation) is
    // a partial form in four plugins one after the other, each with special references of its own
    IReadOnlyCollection<int> IPartialFormTaker.TakePartialForm(IMajorRecordGetter partialForm, IReadOnlyCollection<int> held)
    {
        var addUp = new[]
        {
            (int)Location_FieldIndex.AddedSpecialReferences, (int)Location_FieldIndex.MasterSpecialReferences,
            (int)Location_FieldIndex.AddedUniqueNpcs, (int)Location_FieldIndex.MasterUniqueNpcs,
            (int)Location_FieldIndex.AddedUniqueBaseForms, (int)Location_FieldIndex.LocationCellUniqueReferences,
        };
        PartialFormMixIn.TakeFields(this, partialForm, held.Except(addUp));
        var from = (ILocationGetter)partialForm;
        AddedUniqueBaseForms = PartialFormLists.Add(AddedUniqueBaseForms, LocationCellUniqueReferences, from.AddedUniqueBaseForms?.Select(x => x.DeepCopy()), x => x.GenericBaseForm.FormKey);
        LocationCellUniqueReferences = PartialFormLists.Add(LocationCellUniqueReferences, AddedUniqueBaseForms, from.LocationCellUniqueReferences?.Select(x => x.DeepCopy()), x => x.GenericBaseForm.FormKey);
        PartialFormLists.Remove(from.RemovedUniqueBaseForms, x => x.GenericBaseForm.FormKey, LocationCellUniqueReferences, AddedUniqueBaseForms);
        AddedUniqueNpcs = PartialFormLists.Add(AddedUniqueNpcs, MasterUniqueNpcs, from.AddedUniqueNpcs?.Select(x => x.DeepCopy()), x => x.Actor.FormKey);
        MasterUniqueNpcs = PartialFormLists.Add(MasterUniqueNpcs, AddedUniqueNpcs, from.MasterUniqueNpcs?.Select(x => x.DeepCopy()), x => x.Actor.FormKey);
        PartialFormLists.Remove(from.RemovedUniqueNpcs, x => x.Actor.FormKey, MasterUniqueNpcs, AddedUniqueNpcs);
        AddedSpecialReferences = PartialFormLists.Add(AddedSpecialReferences, MasterSpecialReferences, from.AddedSpecialReferences?.Select(x => x.DeepCopy()), x => (x.LocationRefType.FormKey, x.Marker.FormKey));
        MasterSpecialReferences = PartialFormLists.Add(MasterSpecialReferences, AddedSpecialReferences, from.MasterSpecialReferences?.Select(x => x.DeepCopy()), x => (x.LocationRefType.FormKey, x.Marker.FormKey));
        PartialFormLists.Remove(from.RemovedSpecialReferences, x => x.Marker.FormKey, MasterSpecialReferences, AddedSpecialReferences);
        return held;
    }
}