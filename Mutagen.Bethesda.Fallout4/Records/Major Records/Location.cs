using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Records;

namespace Mutagen.Bethesda.Fallout4
{
    partial class Location : IPartialFormTaker
    {
        [Flags]
        public enum MajorFlag
        {
            InteriorCellUseRefLocationForWorldMapPlayerMarker = 0x0800,
            PartialForm = 0x4000,
        }

        // By the game's code a partial location is read in full on top of the version before: DLCRobot.esm adds four unique people to
        // 002CF0:Fallout4.esm (CommonwealthLocation) this way, and DLCCoast.esm, which holds others, two special references
        IReadOnlyCollection<int> IPartialFormTaker.TakePartialForm(IMajorRecordGetter partialForm, IReadOnlyCollection<int> held)
        {
            var addUp = new[]
            {
                (int)Location_FieldIndex.LocationRefTypeReferencesAdded, (int)Location_FieldIndex.LocationRefTypeReferencesStatic,
                (int)Location_FieldIndex.UniqueActorReferencesAdded, (int)Location_FieldIndex.UniqueActorReferencesStatic,
            };
            PartialFormMixIn.TakeFields(this, partialForm, held.Except(addUp));
            var from = (ILocationGetter)partialForm;
            UniqueActorReferencesAdded = PartialFormLists.Add(UniqueActorReferencesAdded, UniqueActorReferencesStatic, from.UniqueActorReferencesAdded?.Select(x => x.DeepCopy()), x => x.Actor.FormKey);
            UniqueActorReferencesStatic = PartialFormLists.Add(UniqueActorReferencesStatic, UniqueActorReferencesAdded, from.UniqueActorReferencesStatic?.Select(x => x.DeepCopy()), x => x.Actor.FormKey);
            PartialFormLists.Remove(from.UniqueActorReferencesRemoved, x => x.Actor.FormKey, UniqueActorReferencesStatic, UniqueActorReferencesAdded);
            LocationRefTypeReferencesAdded = PartialFormLists.Add(LocationRefTypeReferencesAdded, LocationRefTypeReferencesStatic, from.LocationRefTypeReferencesAdded?.Select(x => x.DeepCopy()), x => (x.LocationRefType.FormKey, x.Ref.FormKey));
            LocationRefTypeReferencesStatic = PartialFormLists.Add(LocationRefTypeReferencesStatic, LocationRefTypeReferencesAdded, from.LocationRefTypeReferencesStatic?.Select(x => x.DeepCopy()), x => (x.LocationRefType.FormKey, x.Ref.FormKey));
            PartialFormLists.Remove(from.LocationRefTypeReferencesRemoved, x => x.Ref.FormKey, LocationRefTypeReferencesStatic, LocationRefTypeReferencesAdded);
            return held;
        }
    }
}
