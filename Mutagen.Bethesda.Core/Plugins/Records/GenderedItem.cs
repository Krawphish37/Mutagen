using Loqui;
using Loqui.Internal;
using System.Collections;
using Noggog.StructuredStrings;
using static Loqui.EqualsMaskHelper;

namespace Mutagen.Bethesda.Plugins.Records
{
    public enum MaleFemaleGender
    {
        Male,
        Female,
    }
    
    // Gives the male and female items without the item type, to compare gendered items of different implementations
    internal interface IGenderedItemEquality
    {
        object? MaleItem { get; }
        object? FemaleItem { get; }
    }

    /// <summary>
    /// An interface for an object exposing readonly Gendered Items
    /// </summary>
    public interface IGenderedItemGetter<out T> : IEnumerable<T>, IPrintable
    {
        /// <summary>
        /// Male item
        /// </summary>
        T Male { get; }

        /// <summary>
        /// Female item
        /// </summary>
        T Female { get; }
        
        T this[MaleFemaleGender gender] { get; }
    }

    /// <summary>
    /// An interface for an object exposing readonly Gendered Items
    /// </summary>
    public interface IGenderedItem<T> : IGenderedItemGetter<T>
    {
        /// <summary>
        /// Male item
        /// </summary>
        new T Male { set; get; }

        /// <summary>
        /// Female item
        /// </summary>
        new T Female { set; get; }
        
        new T this[MaleFemaleGender gender] { get; set; }
    }

    /// <summary>
    /// An object exposing data in a gendered format
    /// </summary>
    public sealed class GenderedItem<T> : IGenderedItem<T>, IGenderedItemEquality
    {
        /// <summary>
        /// Male item
        /// </summary>
        public T Male { get; set; }
        
        /// <summary>
        /// Female item
        /// </summary>
        public T Female { get; set; }

        object? IGenderedItemEquality.MaleItem => Male;
        object? IGenderedItemEquality.FemaleItem => Female;

        public T this[MaleFemaleGender gender]
        {
            get => gender == MaleFemaleGender.Male ? Male : Female;
            set
            {
                if (gender == MaleFemaleGender.Male)
                {
                    Male = value;
                }
                else
                {
                    Female = value;
                }
            }
        }

        /// <summary>
        /// Constructor that takes a male and female item
        /// </summary>
        public GenderedItem(T male, T female)
        {
            Male = male;
            Female = female;
        }

        /// <summary>
        /// Enumerates first the male item, then the female item
        /// </summary>
        public IEnumerator<T> GetEnumerator()
        {
            yield return Male;
            yield return Female;
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        /// <summary>
        /// Prints the male and female items to the stream
        /// </summary>
        /// <param name="sb">Stream to print into</param>
        /// <param name="name">Optional name to include</param>
        public void Print(StructuredStringBuilder sb, string? name)
        {
            GenderedItem.Print(this, sb, name);
        }

        /// <summary>
        /// Equal to another gendered item (of any implementation) whose male and female items are equal
        /// </summary>
        public override bool Equals(object? obj) => GenderedItem.ItemsEqual(Male, Female, obj);

        public override int GetHashCode() => GenderedItem.ItemsHash(Male, Female);
    }

    internal static class GenderedItem
    {
        // Record Equals compares gendered fields with object.Equals, so two reads of the same record (full import and
        // overlay, or two imports, or a copy) must be equal by their male and female items, not by reference.
        public static bool ItemsEqual(object? male, object? female, object? other)
        {
            if (other is not IGenderedItemEquality rhs) return false;
            return ItemEquals(male, rhs.MaleItem) && ItemEquals(female, rhs.FemaleItem);
        }

        // A gendered item can hold a list (e.g. bone data modifiers): lists compare by their items
        private static bool ItemEquals(object? lhs, object? rhs)
        {
            if (lhs is null || rhs is null) return lhs is null && rhs is null;
            if (lhs is string || lhs is not IEnumerable lhsItems || rhs is not IEnumerable rhsItems) return Equals(lhs, rhs);
            var lhsList = lhsItems.Cast<object?>().ToList();
            var rhsList = rhsItems.Cast<object?>().ToList();
            return lhsList.Count == rhsList.Count && lhsList.Zip(rhsList).All(x => ItemEquals(x.First, x.Second));
        }

        public static int ItemsHash(object? male, object? female) => HashCode.Combine(ItemHash(male), ItemHash(female));

        private static int ItemHash(object? item)
        {
            if (item is null || item is string || item is not IEnumerable items) return item?.GetHashCode() ?? 0;
            var hash = new HashCode();
            foreach (var x in items) hash.Add(ItemHash(x));
            return hash.ToHashCode();
        }

        public static void Print<TItem>(IGenderedItemGetter<TItem> item, StructuredStringBuilder sb, string? name)
        {
            sb.AppendLine($"{name} =>");
            sb.AppendLine("[");
            using (sb.IncreaseDepth())
            {
                var male = item.Male;
                if (male is IPrintable mp)
                {
                    mp.Print(sb, "Male");
                }
                else if (male != null)
                {
                    sb.AppendLine($"Male => {male}");
                }

                var female = item.Female;
                if (female is IPrintable fp)
                {
                    fp.Print(sb, "Female");
                }
                else if (female != null)
                {
                    sb.AppendLine($"Female => {female}");
                }
            }

            sb.AppendLine("]");
        }

        /// <summary>
        /// Crystalizes a gendered translation mask field.<br/>
        /// The field is on if either gender is on.  Its sub crystal holds the male entry at index 0
        /// and the female entry at index 1.
        /// </summary>
        public static (bool On, TranslationCrystal? SubCrystal) GetCrystal(
            IGenderedItemGetter<bool>? mask,
            bool defaultOn)
        {
            if (mask == null) return (defaultOn, null);
            return (mask.Male || mask.Female, new TranslationCrystal(new (bool On, TranslationCrystal? SubCrystal)[]
            {
                (mask.Male, null),
                (mask.Female, null),
            }));
        }

        /// <summary>
        /// Crystalizes a gendered translation mask field whose items have translation masks of their own.<br/>
        /// The field is on if either gender is on.  Its sub crystal holds the male entry at index 0
        /// and the female entry at index 1.
        /// </summary>
        public static (bool On, TranslationCrystal? SubCrystal) GetCrystalMask<TMask>(
            IGenderedItemGetter<TMask?>? mask,
            bool defaultOn,
            Func<TMask, bool> onOverall)
            where TMask : class, ITranslationMask
        {
            if (mask == null) return (defaultOn, null);
            var male = GetItemCrystal(mask.Male, defaultOn, onOverall);
            var female = GetItemCrystal(mask.Female, defaultOn, onOverall);
            return (male.On || female.On, new TranslationCrystal(new[] { male, female }));
        }

        private static (bool On, TranslationCrystal? SubCrystal) GetItemCrystal<TMask>(
            TMask? mask,
            bool defaultOn,
            Func<TMask, bool> onOverall)
            where TMask : class, ITranslationMask
        {
            if (mask == null) return (defaultOn, null);
            return (onOverall(mask), mask.GetCrystal());
        }

        // The sub crystal of a gendered field (see GetCrystal); without one both genders are on
        private static bool IsOn(TranslationCrystal? crystal, MaleFemaleGender gender) => crystal?.GetShouldTranslate((ushort)gender) ?? true;

        /// <summary>
        /// Compares the genders of two gendered fields that the translation mask has on
        /// </summary>
        /// <param name="lhs">One field</param>
        /// <param name="rhs">The other field</param>
        /// <param name="itemEquals">Compares two items</param>
        /// <param name="crystal">Sub crystal of the field, as GetCrystal makes it</param>
        /// <param name="empty">The item a gender without a value has.  Where only one gender is compared, an absent field has it.</param>
        public static bool EqualsHelper<TItem>(
            IGenderedItemGetter<TItem>? lhs,
            IGenderedItemGetter<TItem>? rhs,
            Func<TItem, TItem, bool> itemEquals,
            TranslationCrystal? crystal,
            TItem empty = default!)
        {
            if (ReferenceEquals(lhs, rhs)) return true;
            var male = IsOn(crystal, MaleFemaleGender.Male);
            var female = IsOn(crystal, MaleFemaleGender.Female);
            if (male && female && (lhs == null || rhs == null)) return false;
            if (male && !itemEquals(lhs == null ? empty : lhs.Male, rhs == null ? empty : rhs.Male)) return false;
            if (female && !itemEquals(lhs == null ? empty : lhs.Female, rhs == null ? empty : rhs.Female)) return false;
            return true;
        }

        /// <summary>
        /// Compares the genders of two gendered fields that the translation mask has on, whose items have translation masks of their own
        /// </summary>
        /// <param name="lhs">One field</param>
        /// <param name="rhs">The other field</param>
        /// <param name="itemEquals">Compares two items by the sub crystal of their gender</param>
        /// <param name="crystal">Sub crystal of the field, as GetCrystalMask makes it</param>
        /// <param name="empty">The item a gender without a value has.  Where only one gender is compared, an absent field has it.</param>
        public static bool EqualsHelperMask<TItem>(
            IGenderedItemGetter<TItem?>? lhs,
            IGenderedItemGetter<TItem?>? rhs,
            Func<TItem, TItem, TranslationCrystal?, bool> itemEquals,
            TranslationCrystal? crystal,
            TItem? empty = null)
            where TItem : class
        {
            if (ReferenceEquals(lhs, rhs)) return true;
            var male = IsOn(crystal, MaleFemaleGender.Male);
            var female = IsOn(crystal, MaleFemaleGender.Female);
            if (male && female && (lhs == null || rhs == null)) return false;
            return (!male || GenderEquals(MaleFemaleGender.Male)) && (!female || GenderEquals(MaleFemaleGender.Female));

            bool GenderEquals(MaleFemaleGender gender)
            {
                return RefEquality(
                    lhs == null ? empty : lhs[gender],
                    rhs == null ? empty : rhs[gender],
                    out var lhsItem,
                    out var rhsItem,
                    out var isEqual)
                    ? itemEquals(lhsItem, rhsItem, crystal?.GetSubCrystal((ushort)gender))
                    : isEqual;
            }
        }

        /// <summary>
        /// What a gendered field is after a copy from an object that has none: the genders that the translation mask has on are
        /// empty, one that is off keeps its item.  The field is gone once both are empty.
        /// </summary>
        /// <param name="item">The field that is copied to</param>
        /// <param name="crystal">Sub crystal of the field, as GetCrystal or GetCrystalMask makes it</param>
        /// <param name="empty">The item a gender without a value has</param>
        public static IGenderedItem<TItem>? CopyAbsent<TItem>(
            IGenderedItem<TItem>? item,
            TranslationCrystal? crystal,
            TItem empty = default!)
        {
            if (item == null) return null;
            var male = IsOn(crystal, MaleFemaleGender.Male) ? empty : item.Male;
            var female = IsOn(crystal, MaleFemaleGender.Female) ? empty : item.Female;
            if (Equals(male, empty) && Equals(female, empty)) return null;
            return new GenderedItem<TItem>(male, female);
        }

        /// <summary>
        /// What a gendered field is after a copy from an object that has none, for items with translation masks of their own:
        /// one of which only some fields are on keeps the others.
        /// </summary>
        /// <param name="item">The field that is copied to</param>
        /// <param name="crystal">Sub crystal of the field, as GetCrystalMask makes it</param>
        /// <param name="errorMask">Error mask builder</param>
        /// <param name="copyPart">Empties the fields of an item that its mask has on</param>
        /// <param name="empty">The item a gender without a value has</param>
        internal static IGenderedItem<TItem>? CopyAbsent<TItem>(
            IGenderedItem<TItem>? item,
            TranslationCrystal? crystal,
            ErrorMaskBuilder? errorMask,
            Action<TItem, ErrorMaskBuilder?, TranslationCrystal> copyPart,
            TItem empty = default!)
        {
            if (item == null) return null;
            var male = Rest(item.Male, MaleFemaleGender.Male);
            var female = Rest(item.Female, MaleFemaleGender.Female);
            if (Equals(male, empty) && Equals(female, empty)) return null;
            return new GenderedItem<TItem>(male, female);

            TItem Rest(TItem existing, MaleFemaleGender gender)
            {
                if (!IsOn(crystal, gender)) return existing;
                if (existing == null || !crystal.TakesPart((int)gender, out var part)) return empty;
                copyPart(existing, errorMask, part);
                return existing;
            }
        }

        /// <summary>
        /// Copies into the item of a gender, when the target has one and its translation mask has only some of its fields on: the others stay.
        /// </summary>
        /// <param name="item">The item that is copied to</param>
        /// <param name="rhs">The item that is copied; null when the source has none</param>
        /// <param name="crystal">Sub crystal of the field, as GetCrystalMask makes it</param>
        /// <param name="gender">Which gender's items they are</param>
        /// <param name="errorMask">Error mask builder</param>
        /// <param name="copyPart">Copies the fields that the mask has on</param>
        /// <returns>The target's item; null when the source's is to be copied as a whole</returns>
        internal static TItem? CopyPart<TItem, TGetter>(
            TItem? item,
            TGetter? rhs,
            TranslationCrystal? crystal,
            MaleFemaleGender gender,
            ErrorMaskBuilder? errorMask,
            Action<TItem, TGetter?, ErrorMaskBuilder?, TranslationCrystal> copyPart)
            where TItem : class
            where TGetter : class
        {
            if (item == null || !crystal.TakesPart((int)gender, out var part)) return null;
            copyPart(item, rhs, errorMask, part);
            return item;
        }

        public static GenderedItem<Exception?>? Combine(GenderedItem<Exception?>? lhs, GenderedItem<Exception?>? rhs)
        {
            if (lhs == null) return rhs;
            if (rhs == null) return lhs;
            return new GenderedItem<Exception?>(
                lhs.Male ?? rhs.Male,
                lhs.Female ?? rhs.Female);
        }

        public static MaskItem<bool, GenderedItem<TMask?>?>? EqualityMaskHelper<TItem, TMask>(
            IGenderedItemGetter<TItem>? lhs,
            IGenderedItemGetter<TItem>? rhs,
            Func<TItem, TItem, Include, TMask> maskGetter,
            Include include)
            where TMask : class, IMask<bool>
        {
            if (lhs == null || rhs == null)
            {
                if (lhs == null && rhs == null)
                {
                    return include == Include.All ? new MaskItem<bool, GenderedItem<TMask?>?>(true, default) : null;
                }

                return new MaskItem<bool, GenderedItem<TMask?>?>(false, default);
            }
            else
            {
                var maleMask = maskGetter(lhs.Male, rhs.Male, include);
                var femaleMask = maskGetter(lhs.Female, rhs.Female, include);
                var maleEqual = maleMask.All((b) => b);
                var femaleEqual = femaleMask.All((b) => b);
                var overall = maleEqual && femaleEqual;
                if (!overall || include == Include.All)
                {
                    return new MaskItem<bool, GenderedItem<TMask?>?>(
                        overall,
                        new GenderedItem<TMask?>(
                            male: !maleEqual || include == Include.All ? maleMask : null,
                            female: !femaleEqual || include == Include.All ? femaleMask : null));
                }

                return null;
            }
        }

        public static MaskItem<bool, GenderedItem<MaskItem<bool, TMask?>?>?>? EqualityMaskHelper<TItem, TMask>(
            IGenderedItemGetter<TItem>? lhs,
            IGenderedItemGetter<TItem>? rhs,
            Func<TItem, TItem, Include, MaskItem<bool, TMask?>?> maskGetter,
            Include include)
            where TMask : class, IMask<bool>
        {
            if (lhs == null || rhs == null)
            {
                if (lhs == null && rhs == null)
                {
                    return include == Include.All
                        ? new MaskItem<bool, GenderedItem<MaskItem<bool, TMask?>?>?>(true, default)
                        : null;
                }

                return new MaskItem<bool, GenderedItem<MaskItem<bool, TMask?>?>?>(false, default);
            }
            else
            {
                var maleMask = maskGetter(lhs.Male, rhs.Male, include);
                var femaleMask = maskGetter(lhs.Female, rhs.Female, include);
                var maleEqual = maleMask?.Overall ?? true;
                var femaleEqual = femaleMask?.Overall ?? true;
                var overall = maleEqual && femaleEqual;
                if (!overall || include == Include.All)
                {
                    return new MaskItem<bool, GenderedItem<MaskItem<bool, TMask?>?>?>(
                        overall,
                        new GenderedItem<MaskItem<bool, TMask?>?>(
                            male: !maleEqual || include == Include.All ? maleMask : null,
                            female: !femaleEqual || include == Include.All ? femaleMask : null));
                }

                return null;
            }
        }

        public static MaskItem<bool, GenderedItem<bool>?>? EqualityMaskHelper<TItem>(
            IGenderedItemGetter<TItem>? lhs,
            IGenderedItemGetter<TItem>? rhs,
            Func<TItem, TItem, Include, bool> maskGetter,
            Include include)
        {
            if (lhs == null || rhs == null)
            {
                if (lhs == null && rhs == null)
                {
                    return include == Include.All ? new MaskItem<bool, GenderedItem<bool>?>(true, default) : null;
                }

                return new MaskItem<bool, GenderedItem<bool>?>(false, default);
            }
            else
            {
                var maleMask = maskGetter(lhs.Male, rhs.Male, include);
                var femaleMask = maskGetter(lhs.Female, rhs.Female, include);
                // Two halves that both differ don't make the field equal
                bool overall = maleMask && femaleMask;
                if (!overall || include == Include.All)
                {
                    return new MaskItem<bool, GenderedItem<bool>?>(
                        overall,
                        new GenderedItem<bool>(maleMask, femaleMask));
                }

                return null;
            }
        }

        public static bool AllMask<TItem, TMask>(MaskItem<TItem, GenderedItem<TMask?>?>? item, Func<TItem, bool> eval)
            where TMask : class, IMask<TItem>
        {
            if (item == null) return true;
            if (!eval(item.Overall)) return false;
            if (item.Specific == null) return true;
            if (item.Specific.Male != null && !item.Specific.Male.All(eval)) return false;
            if (item.Specific.Female != null && !item.Specific.Female.All(eval)) return false;
            return true;
        }

        public static bool AllMask<TItem, TMask>(MaskItem<TItem, GenderedItem<MaskItem<TItem, TMask?>?>?>? item,
            Func<TItem, bool> eval)
            where TMask : class, IMask<TItem>
        {
            if (item == null) return true;
            if (!eval(item.Overall)) return false;
            if (item.Specific == null) return true;
            if (item.Specific.Male != null)
            {
                if (!eval(item.Specific.Male.Overall)) return false;
                if (item.Specific.Male.Specific != null && !item.Specific.Male.Specific.All(eval)) return false;
            }

            if (item.Specific.Female != null)
            {
                if (!eval(item.Specific.Female.Overall)) return false;
                if (item.Specific.Female.Specific != null && !item.Specific.Female.Specific.All(eval)) return false;
            }

            return true;
        }

        public static bool All<TItem>(MaskItem<TItem, GenderedItem<TItem>?>? item, Func<TItem, bool> eval)
        {
            if (item == null) return true;
            if (!eval(item.Overall)) return false;
            if (item.Specific == null) return true;
            if (!eval(item.Specific.Male)) return false;
            if (!eval(item.Specific.Female)) return false;
            return true;
        }

        public static bool AnyMask<TItem, TMask>(MaskItem<TItem, GenderedItem<TMask?>?>? item, Func<TItem, bool> eval)
            where TMask : class, IMask<TItem>
        {
            if (item == null) return false;
            if (eval(item.Overall)) return true;
            if (item.Specific == null) return false;
            if (item.Specific.Male != null && item.Specific.Male.Any(eval)) return true;
            if (item.Specific.Female != null && item.Specific.Female.Any(eval)) return true;
            return false;
        }

        public static bool AnyMask<TItem, TMask>(MaskItem<TItem, GenderedItem<MaskItem<TItem, TMask?>?>?>? item,
            Func<TItem, bool> eval)
            where TMask : class, IMask<TItem>
        {
            if (item == null) return false;
            if (eval(item.Overall)) return true;
            if (item.Specific == null) return false;
            if (item.Specific.Male != null)
            {
                if (eval(item.Specific.Male.Overall)) return true;
                if (item.Specific.Male.Specific != null && item.Specific.Male.Specific.Any(eval)) return true;
            }

            if (item.Specific.Female != null)
            {
                if (eval(item.Specific.Female.Overall)) return true;
                if (item.Specific.Female.Specific != null && item.Specific.Female.Specific.Any(eval)) return true;
            }

            return false;
        }

        public static bool Any<TItem>(MaskItem<TItem, GenderedItem<TItem>?>? item, Func<TItem, bool> eval)
        {
            if (item == null) return false;
            if (eval(item.Overall)) return true;
            if (item.Specific == null) return false;
            if (eval(item.Specific.Male)) return true;
            if (eval(item.Specific.Female)) return true;
            return false;
        }

        public static MaskItem<TRet, GenderedItem<TRet>?>? TranslateHelper<TItem, TRet>(
            MaskItem<TItem, GenderedItem<TItem>?>? mask, Func<TItem, TRet> eval)
        {
            if (mask == null)
            {
                return null;
            }
            else
            {
                return new MaskItem<TRet, GenderedItem<TRet>?>(
                    eval(mask.Overall),
                    mask.Specific == null
                        ? null
                        : new GenderedItem<TRet>(eval(mask.Specific.Male), eval(mask.Specific.Female)));
            }
        }

        public static MaskItem<TRet, GenderedItem<TRetMask?>?>? TranslateHelper<TItem, TMask, TRet, TRetMask>(
            MaskItem<TItem, GenderedItem<TMask?>?>? mask,
            Func<TItem, TRet> eval,
            Func<TMask?, Func<TItem, TRet>, TRetMask?> maskConv)
            where TMask : class, IMask<TItem>
            where TRetMask : class, IMask<TRet>
        {
            if (mask == null)
            {
                return null;
            }
            else
            {
                return new MaskItem<TRet, GenderedItem<TRetMask?>?>(
                    eval(mask.Overall),
                    mask.Specific == null
                        ? null
                        : new GenderedItem<TRetMask?>(maskConv(mask.Specific.Male, eval),
                            maskConv(mask.Specific.Female, eval)));
            }
        }

        public static MaskItem<bool, GenderedItem<TMask?>?>? HasBeenSetHelper<TItem, TMask>(
            IGenderedItemGetter<TItem>? item, Func<TItem, TMask?> getter)
            where TMask : class, IMask<bool>
        {
            if (item == null)
            {
                return null;
            }
            else
            {
                return new MaskItem<bool, GenderedItem<TMask?>?>(
                    true,
                    new GenderedItem<TMask?>(
                        getter(item.Male),
                        getter(item.Female)));
            }
        }

        public static MaskItem<bool, GenderedItem<MaskItem<bool, TMask?>?>?>? HasBeenSetMaskHelper<TItem, TMask>(
            IGenderedItemGetter<TItem?>? item,
            Func<TItem, TMask?> getter)
            where TItem : class
            where TMask : class, IMask<bool>
        {
            if (item == null)
            {
                return null;
            }
            else
            {
                var maleMask = item.Male == null ? null : getter(item.Male);
                var femaleMask = item.Female == null ? null : getter(item.Female);
                var maleHas = maleMask?.Any(i => i) ?? false;
                var femaleHas = femaleMask?.Any(i => i) ?? false;
                return new MaskItem<bool, GenderedItem<MaskItem<bool, TMask?>?>?>(
                    true,
                    new GenderedItem<MaskItem<bool, TMask?>?>(
                        new MaskItem<bool, TMask?>(maleHas, maleMask),
                        new MaskItem<bool, TMask?>(femaleHas, femaleMask)));
            }
        }

        public static MaskItem<TRet, GenderedItem<MaskItem<TRet, TRetMask?>?>?>? TranslateHelper<TItem, TMask, TRet,
            TRetMask>(
            MaskItem<TItem, GenderedItem<MaskItem<TItem, TMask?>?>?>? mask,
            Func<TItem, TRet> eval,
            Func<TMask?, Func<TItem, TRet>, TRetMask?> maskConv)
            where TMask : class, IMask<TItem>
            where TRetMask : class, IMask<TRet>
        {
            if (mask == null)
            {
                return null;
            }
            else
            {
                return new MaskItem<TRet, GenderedItem<MaskItem<TRet, TRetMask?>?>?>(
                    eval(mask.Overall),
                    mask.Specific == null
                        ? null
                        : new GenderedItem<MaskItem<TRet, TRetMask?>?>(
                            mask.Specific.Male == null
                                ? null
                                : new MaskItem<TRet, TRetMask?>(eval(mask.Specific.Male.Overall),
                                    maskConv(mask.Specific.Male.Specific, eval)),
                            mask.Specific.Female == null
                                ? null
                                : new MaskItem<TRet, TRetMask?>(eval(mask.Specific.Female.Overall),
                                    maskConv(mask.Specific.Female.Specific, eval))));
            }
        }
    }
}
