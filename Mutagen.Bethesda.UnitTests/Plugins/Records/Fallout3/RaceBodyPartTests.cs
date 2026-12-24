using System.IO.Abstractions;
using System.Text;
using Mutagen.Bethesda.Fallout3;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Records;
using Mutagen.Bethesda.Testing.AutoData;
using Noggog;
using Shouldly;
using Xunit;

namespace Mutagen.Bethesda.UnitTests.Plugins.Records.Fallout3;

public class RaceBodyPartTests
{
    private static byte[] Subrecord(string type, string text) =>
        [.. Encoding.ASCII.GetBytes(type), (byte)(text.Length + 1), 0, .. Encoding.ASCII.GetBytes(text), 0];

    // The games' files hold the icon in front of the model. Earlier versions wrote a new part with the icon last
    [Theory, MutagenModAutoData(GameRelease.FalloutNV)]
    public void IconInFrontOfTheModel_BelongsToThePart(IFileSystem fileSystem, DirectoryPath existingDirectory, ModKey modKey) =>
        IconBelongsToThePart(iconLast: false, fileSystem, existingDirectory, modKey);

    [Theory, MutagenModAutoData(GameRelease.FalloutNV)]
    public void IconBehindTheModel_BelongsToThePart(IFileSystem fileSystem, DirectoryPath existingDirectory, ModKey modKey) =>
        IconBelongsToThePart(iconLast: true, fileSystem, existingDirectory, modKey);

    private static void IconBelongsToThePart(bool iconLast, IFileSystem fileSystem, DirectoryPath existingDirectory, ModKey modKey)
    {
        var mod = new Fallout3Mod(modKey, Fallout3Release.FalloutNV);
        var body = new BodyData();
        foreach (var name in new[] { "A", "B" })
        {
            body.BodyParts.Add(new BodyPartItem
            {
                BodyPartNumber = name == "A" ? Race.BodyPart.LeftHand : Race.BodyPart.RightHand,
                Icons = new Icons { LargeIconFilename = $"{name}.dds" },
                Model = new Model { File = $"{name}.nif" },
            });
        }
        mod.Races.AddNew().BodyData = new GenderedItem<BodyData?>(body, null);
        var path = Path.Combine(existingDirectory, modKey.FileName);
        mod.BeginWrite.ToPath(path).WithNoLoadOrder().WithFileSystem(fileSystem).Write();
        var written = fileSystem.File.ReadAllBytes(path);

        if (iconLast)
        {
            var turned = written.ToArray();
            foreach (var name in new[] { "A", "B" })
            {
                var icon = Subrecord("ICON", $"{name}.dds");
                var model = Subrecord("MODL", $"{name}.nif");
                byte[] asWritten = [.. icon, .. model];
                var at = turned.AsSpan().IndexOf(asWritten);
                at.ShouldBeGreaterThan(0);
                byte[] other = [.. model, .. icon];
                other.CopyTo(turned.AsSpan(at));
            }
            fileSystem.File.WriteAllBytes(path, turned);
        }

        using var overlay = Fallout3Mod.Create(Fallout3Release.FalloutNV).FromPath(path).WithFileSystem(fileSystem).Construct();
        var full = Fallout3Mod.Create(Fallout3Release.FalloutNV).FromPath(path).WithFileSystem(fileSystem).Mutable().Construct();
        foreach (var read in new IFallout3ModGetter[] { overlay, full })
        {
            var parts = read.Races.First().BodyData!.Male!.BodyParts;
            parts.Select(x => x.BodyPartNumber).ShouldBe([Race.BodyPart.LeftHand, Race.BodyPart.RightHand]);
            parts.Select(x => x.Icons?.LargeIconFilename.GivenPath).ShouldBe(["A.dds", "B.dds"]);
            parts.Select(x => x.Model?.File).ShouldBe(["A.nif", "B.nif"]);

            var again = Path.Combine(existingDirectory, $"again{(ReferenceEquals(read, full) ? 1 : 0)}", modKey.FileName);
            fileSystem.Directory.CreateDirectory(Path.GetDirectoryName(again)!);
            read.BeginWrite.ToPath(again).WithNoLoadOrder().WithFileSystem(fileSystem).Write();
            fileSystem.File.ReadAllBytes(again).ShouldBe(written);
        }
    }
}
