using System;
using System.IO;
using GlassCounterPortrait;
using UnityEngine;

internal static class SpriteIdentityTests
{
    private static int assertions;

    private static void Main()
    {
        DistinctObjectsDoNotShareOwnership();
        ExactSpriteOwnershipRejectsAmbiguity();
        SameModAliasesHaveOneOwner();
        OwnershipTracksRegistrationAndEnabledState();
        DerivedSpritesUseTextureOwnership();
        CopiedTexturesResolveByUniquePixels();
        CopiedTextureAmbiguityAndReferencePriority();
        SignatureIndexTracksCurrentAssetsAndCachesPixels();
        UnreadableAndDimensionMismatchedTexturesStayUnknown();
        ExactSpriteTakesPriorityOverSharedTexture();
        OwnershipIsIndependentOfCachedKeys();
        InvalidOwnersAndMissingObjectsAreRejected();
        SamplingOnlyRejectsAndNeverEstablishesOwnership();
        PixelWorkIsBoundedAndResumesOnLaterFrames();
        CandidateWorkIsBoundedEvenForCachedSamples();
        PendingOwnershipTracksRegistrationAndCancellation();
        HashesCoverWideTexturesInRowOrder();
        ByteColorsRoundTripExactly();
        TextureReadArgumentFailuresStayLocal();
        PendingWorkReusesRegistrationUntilRefresh();
        TextureUpdatesInvalidateOwnershipAndPartialHashes();
        UnreadablePortraitUsesOnlyItsMatchingFile();
        FileOwnershipRequiresAnEnabledModAndTheExpectedFile();
        FileOwnershipRejectsCollisionsAndKeepsReferencePriority();
        DynamicImagesCannotReuseOldFileEvidence();
        BindingAnUnreadablePortraitUsesItsRenderedFingerprint();
        RawReadbackPreservesEveryFingerprintChannel();
        BundledCatalogRecognizesTheReportedPortraitAndADialogueFace();
        Console.WriteLine("PASS: " + assertions + " sprite ownership assertions (actual SpriteIdentity.cs).");
    }

    private static LoadedMod Mod(string id, string name = null)
    {
        var mod = new LoadedMod { Manifest = new ModManifest { ID = id, Name = name ?? id + " display" } };
        ModLoader.RegisteredMods.Add(mod);
        return mod;
    }

    private static Sprite Image(Texture2D texture = null)
    {
        return new Sprite { name = "generic portrait", texture = texture ?? new Texture2D { name = "generic texture" } };
    }

    private static Texture2D CopyTexture(Texture2D source)
    {
        var copy = new Texture2D(source.width, source.height);
        copy.Pixels = (Color32[])source.Pixels.Clone();
        return copy;
    }

    private static void Reset() { ModLoader.RegisteredMods.Clear(); Texture2D.BeginFrame(); }

    // A two-by-two RGBA PNG and the hash of its pixels in Unity's bottom-to-top row order.
    // The second fingerprint changes only the red channel of the top-left pixel.
    private const string Png = "iVBORw0KGgoAAAANSUhEUgAAAAIAAAACCAYAAABytg0kAAAAEklEQVR4nGP4z8DwHwyBNJgAAEDRBvrma+v4AAAAAElFTkSuQmCC";
    private const string FileHash = "63718cc5562621f9e1009b0bd21bde617e73d7d02e6a080058c085572c167273";
    private const string Pixels = "2x2:H8PD6YQdfl3avQcJ4+056Hofg8lYYN7R++iWaI9hWwU=";
    private const string DifferentPixels = "2x2:BN0ZhOjcjPnIXZMkTDbZwpzHY4N9KoOImtSCZi3Ga+E=";
    private const string Pack = "PortraitRetextureEdgeFix";
    private const string Picture = "Art/base/maleUpper7_1.png";

    private static string CatalogRow(string mod, string fingerprint, string file)
    {
        return string.Join("\t", mod, fingerprint, file, FileHash);
    }

    private static SpriteIdentity WithCatalog(params string[] rows)
    {
        Reset();
        ModHelper.Files.Clear();
        ModHelper.Reads.Clear();
        return new SpriteIdentity(new PortraitFileCatalog(new StringReader(string.Join("\n", rows))));
    }

    private static Sprite PrivateImage(SpriteIdentity identity, string pixels)
    {
        var sprite = Image(new Texture2D(2, 2) { Unreadable = true });
        sprite.name = "maleUpper7";
        identity.RememberFingerprint(sprite, pixels);
        return sprite;
    }

    private static void UnreadablePortraitUsesOnlyItsMatchingFile()
    {
        var identity = WithCatalog(CatalogRow(Pack, Pixels, Picture),
            CatalogRow(Pack, DifferentPixels, "Art/faces/another.png"));
        Mod(Pack, "可能是麦的");
        ModHelper.Files[(Pack, Picture)] = Convert.FromBase64String(Png);
        Sprite image = PrivateImage(identity, Pixels);
        Owner(identity, image, Pack, "可能是麦的");
        Owner(identity, image, Pack, "可能是麦的");
        Check(identity.TryGetOwner(image, out string id, out _, true) && id == Pack,
            "the apply-to-mod action confirms the file-backed portrait");
        Check(ModHelper.Reads.Count == 1 && ModHelper.Reads[0] == (Pack, Picture),
            "only the matching installed PNG is verified, without repeated file reads");
        Check(image.texture.SampleReads == 0 && image.texture.WholeReads == 0 && image.texture.PixelReads == 0,
            "an unreadable portrait is recognized without any source texture read");
    }

    private static void FileOwnershipRequiresAnEnabledModAndTheExpectedFile()
    {
        var identity = WithCatalog(CatalogRow(Pack, Pixels, Picture));
        LoadedMod pack = Mod(Pack);
        pack.IsEnabled = false;
        Sprite original = PrivateImage(identity, Pixels);
        ModHelper.Files[(Pack, Picture)] = Convert.FromBase64String(Png);
        Unknown(identity, original);
        pack.IsEnabled = true;
        Unknown(identity, PrivateImage(identity, DifferentPixels));
        Check(ModHelper.Reads.Count == 0, "disabled mods and differently painted sprites with the same name trigger no PNG reads");
        Owner(identity, original, Pack, Pack + " display");
        pack.IsEnabled = false;
        Unknown(identity, original);

        identity = WithCatalog(CatalogRow(Pack, Pixels, Picture));
        Mod(Pack);
        Sprite delayed = PrivateImage(identity, Pixels);
        Unknown(identity, delayed);
        Check(ModHelper.Reads.Count == 1, "a missing installed PNG cannot establish an owner");
        ModHelper.Files[(Pack, Picture)] = Convert.FromBase64String(Png);
        Owner(identity, delayed, Pack, Pack + " display");
        Check(ModHelper.Reads.Count == 2, "a later probe can recover when a temporarily missing PNG becomes available");
        identity = WithCatalog(CatalogRow(Pack, Pixels, Picture));
        Mod(Pack);
        var alteredPng = Convert.FromBase64String(Png);
        alteredPng[45] ^= 1;
        ModHelper.Files[(Pack, Picture)] = alteredPng;
        Unknown(identity, PrivateImage(identity, Pixels));
        Check(ModHelper.Reads.Count == 1, "a changed installed PNG cannot establish an owner from stale catalogue data");
    }

    private static void FileOwnershipRejectsCollisionsAndKeepsReferencePriority()
    {
        const string other = "other_art_pack";
        var identity = WithCatalog(CatalogRow(Pack, Pixels, Picture), CatalogRow(other, Pixels, Picture));
        Mod(Pack);
        LoadedMod secondPack = Mod(other);
        ModHelper.Files[(Pack, Picture)] = ModHelper.Files[(other, Picture)] = Convert.FromBase64String(Png);
        Sprite image = PrivateImage(identity, Pixels);
        Unknown(identity, image);
        secondPack.IsEnabled = false;
        Owner(identity, image, Pack, Pack + " display");
        LoadedMod actualOwner = Mod("registered");
        actualOwner.Textures["portrait"] = image.texture;
        Owner(identity, image, "registered", "registered display");
        actualOwner.Textures.Clear();
        secondPack.IsEnabled = true;
        actualOwner.Sprites["portrait"] = image;
        Owner(identity, image, "registered", "registered display");
    }

    private static void DynamicImagesCannotReuseOldFileEvidence()
    {
        var identity = WithCatalog(CatalogRow(Pack, Pixels, Picture));
        Mod(Pack);
        ModHelper.Files[(Pack, Picture)] = Convert.FromBase64String(Png);
        Sprite image = PrivateImage(identity, Pixels);
        Owner(identity, image, Pack, Pack + " display");
        image.texture.updateCount++;
        Unknown(identity, image);
        identity.RememberFingerprint(image, DifferentPixels);
        Unknown(identity, image);
    }

    private static void BindingAnUnreadablePortraitUsesItsRenderedFingerprint()
    {
        var identity = WithCatalog(CatalogRow(Pack, Pixels, Picture));
        Mod(Pack);
        ModHelper.Files[(Pack, Picture)] = Convert.FromBase64String(Png);
        var image = Image(new Texture2D(2, 2) { Unreadable = true });
        image.AllowFullRectReadback = true;
        image.texture.Pixels = new[] {
            new Color32 { b = 255, a = 255 }, new Color32 { a = 255 },
            new Color32 { r = 255, a = 255 }, new Color32 { g = 255, a = 255 }
        };
        int blits = Graphics.BlitCount;
        Check(identity.Get(image) == "image:" + Pixels,
            "binding an unreadable sprite fingerprints the displayed pixels in their original row order");
        Owner(identity, image, Pack, Pack + " display");
        Check(identity.Get(image) == "image:" + Pixels && Graphics.BlitCount == blits + 1 &&
              image.texture.PixelReads == 0 && image.texture.SampleReads == 0 && image.texture.WholeReads == 0,
            "re-binding unchanged art reuses its display fingerprint and does not read the unreadable source directly");
        image.texture.Pixels[2].r = 254;
        image.texture.updateCount++;
        Check(identity.Get(image) == "image:" + DifferentPixels && Graphics.BlitCount == blits + 2,
            "re-binding changed artwork on the same sprite computes a new fingerprint");
        Unknown(identity, image);
        Check(ModHelper.Reads.Count == 1, "only the original matching file was read");
    }

    private static void RawReadbackPreservesEveryFingerprintChannel()
    {
        Reset();
        var identity = new SpriteIdentity();
        var image = Image(new Texture2D(1, 1) { Unreadable = true });
        image.AllowFullRectReadback = true;
        for (int channel = 0; channel < 4; channel++)
        {
            var rgba = new byte[4];
            rgba[channel] = 127;
            image.texture.Pixels[0] = new Color32 { r = rgba[0], g = rgba[1], b = rgba[2], a = rgba[3] };
            image.texture.updateCount++;
            var expected = System.Security.Cryptography.SHA256.HashData(rgba);
            Check(identity.Get(image) == "image:1x1:" + Convert.ToBase64String(expected),
                "the raw portrait fingerprint preserves RGBA channel " + channel);
        }
    }

    private static void BundledCatalogRecognizesTheReportedPortraitAndADialogueFace()
    {
        Reset();
        ModHelper.Files.Clear();
        ModHelper.Reads.Clear();
        var pack = Mod(Pack);
        var catalog = PortraitFileCatalog.Bundled;
        Check(!catalog.Claims(pack, "1728x1266:spIvD60r8S2BixAnTaBVsNTJU7H/ttiVvmQWGLBunvM=") &&
              ModHelper.Reads.Contains((Pack, Picture)),
            "the production resource checks the installed PNG for the maleUpper7 portrait seen in the report");
        Check(!catalog.Claims(pack, "1728x1266:RIwh3pBUMXidRiB1tGO8RKms6DttllxkuZmIAG8r/8U=") &&
              ModHelper.Reads.Contains((Pack, "Art/faces/admin_4.png")),
            "the production resource also indexes a dialogue face and requires its installed PNG");
    }

    private static bool Resolve(SpriteIdentity identity, Sprite image, out string id, out string name)
    {
        bool bounded = true, hiddenUntilComplete = true;
        for (int frame = 0; frame < 10000; frame++)
        {
            bool result = identity.TryGetOwner(image, out id, out name);
            bounded &= Texture2D.FrameReadPixels <= 16384;
            if (!identity.IsOwnerLookupPending)
            {
                Check(bounded, "all ownership pixel reads stay within the per-frame budget");
                Check(hiddenUntilComplete, "pending work cannot expose an unverified owner");
                return result;
            }
            hiddenUntilComplete &= !result && id == "" && name == "";
            Texture2D.BeginFrame();
        }
        throw new InvalidOperationException("Ownership lookup did not finish.");
    }

    private static void Owner(SpriteIdentity identity, Sprite image, string id, string name)
    {
        string actualId, actualName;
        Check(Resolve(identity, image, out actualId, out actualName), "Expected an owner: " + id);
        Check(actualId == id, "Expected mod ID " + id + "; got " + actualId);
        Check(actualName == name, "Expected mod name " + name + "; got " + actualName);
    }

    private static void Unknown(SpriteIdentity identity, Sprite image)
    {
        string id, name;
        Check(!Resolve(identity, image, out id, out name), "Unknown or ambiguous image must be rejected.");
        Check(id == "" && name == "", "Failure must clear both output strings.");
    }

    private static void Check(bool condition, string message)
    {
        assertions++;
        if (!condition) throw new InvalidOperationException(message);
    }

    private static void DistinctObjectsDoNotShareOwnership()
    {
        Reset();
        var identity = new SpriteIdentity();
        Sprite first = Image(), second = Image(), unregistered = Image();
        Mod("alpha").Sprites["portrait"] = first;
        Mod("beta").PaperSprites["portrait"] = second;
        Owner(identity, first, "alpha", "alpha display");
        Owner(identity, second, "beta", "beta display");
        Unknown(identity, unregistered);
    }

    private static void ExactSpriteOwnershipRejectsAmbiguity()
    {
        Reset();
        var identity = new SpriteIdentity();
        Sprite image = Image();
        Mod("alpha").Sprites["portrait"] = image;
        LoadedMod beta = Mod("beta");
        beta.PaperSprites["portrait"] = image;
        Unknown(identity, image);
        beta.PaperSprites.Clear();
        Owner(identity, image, "alpha", "alpha display");
        beta.Sprites["different-key"] = image;
        Unknown(identity, image);
    }

    private static void SameModAliasesHaveOneOwner()
    {
        Reset();
        var identity = new SpriteIdentity();
        Sprite image = Image();
        LoadedMod alpha = Mod("alpha", "   ");
        alpha.Sprites["first"] = image;
        alpha.Sprites["alias"] = image;
        alpha.PaperSprites["paper-alias"] = image;
        Owner(identity, image, "alpha", "alpha");
        LoadedMod sameId = Mod("alpha", "Named alpha");
        sameId.PaperSprites["same-mod"] = image;
        Owner(identity, image, "alpha", "Named alpha");
    }

    private static void OwnershipTracksRegistrationAndEnabledState()
    {
        Reset();
        var identity = new SpriteIdentity();
        Sprite image = Image();
        LoadedMod alpha = Mod("alpha");
        Unknown(identity, image);
        alpha.Sprites["late-registration"] = image;
        Owner(identity, image, "alpha", "alpha display");
        alpha.IsEnabled = false;
        Unknown(identity, image);
        alpha.IsEnabled = true;
        Owner(identity, image, "alpha", "alpha display");
        LoadedMod beta = Mod("beta");
        beta.Sprites["also-late"] = image;
        Unknown(identity, image);
        beta.IsEnabled = false;
        Owner(identity, image, "alpha", "alpha display");
        alpha.Sprites.Clear();
        Unknown(identity, image);
    }

    private static void DerivedSpritesUseTextureOwnership()
    {
        Reset();
        var identity = new SpriteIdentity();
        var texture = new Texture2D { name = "generic texture" };
        Sprite derived = Image(texture);
        LoadedMod alpha = Mod("alpha");
        alpha.Textures["portrait"] = texture;
        Owner(identity, derived, "alpha", "alpha display");
        alpha.Textures["alias"] = texture;
        Owner(identity, derived, "alpha", "alpha display");
        LoadedMod beta = Mod("beta");
        beta.Textures["same-name-distinct-object"] = new Texture2D { name = texture.name };
        Owner(identity, derived, "alpha", "alpha display");
        beta.Sprites["sharing-texture"] = Image(texture);
        Unknown(identity, derived);
        beta.IsEnabled = false;
        Owner(identity, derived, "alpha", "alpha display");
        alpha.Textures.Clear();
        Unknown(identity, derived);
        alpha.Sprites["registered-sprite"] = Image(texture);
        Owner(identity, derived, "alpha", "alpha display");
        alpha.Sprites.Clear();
        alpha.PaperSprites["registered-paper"] = Image(texture);
        Owner(identity, derived, "alpha", "alpha display");
        alpha.PaperSprites.Clear();
        alpha.Textures["Paper/portrait"] = texture;
        Owner(identity, derived, "alpha", "alpha display");
        beta.IsEnabled = true;
        Unknown(identity, derived);
        beta.Sprites.Clear();
        beta.PaperSprites["paper-sharing-texture"] = Image(texture);
        Unknown(identity, derived);
        beta.PaperSprites.Clear();
        beta.Textures["another-owner"] = texture;
        Unknown(identity, derived);
    }

    private static void CopiedTexturesResolveByUniquePixels()
    {
        Reset();
        var identity = new SpriteIdentity();
        Sprite source = Image(new Texture2D(3, 2));
        for (int i = 0; i < source.texture.Pixels.Length; i++)
            source.texture.Pixels[i] = new Color32 { r = (byte)(i * 17), g = 4, b = 9, a = 255 };
        LoadedMod alpha = Mod("alpha", "Alpha portraits");
        alpha.Sprites["source"] = source;
        Sprite copied = Image(CopyTexture(source.texture));
        Owner(identity, copied, "alpha", "Alpha portraits");
        Check(source.texture.PixelReads == 1 && copied.texture.PixelReads == 1,
            "building the lazy signature index reads source and candidate pixels once");
        Owner(identity, copied, "alpha", "Alpha portraits");
        Check(source.texture.PixelReads == 1 && copied.texture.PixelReads == 1,
            "texture signatures are cached by texture reference");

        alpha.PaperSprites["same-mod-alias"] = Image(CopyTexture(source.texture));
        Owner(identity, copied, "alpha", "Alpha portraits");
        Check(alpha.PaperSprites["same-mod-alias"].texture.PixelReads == 1,
            "different matching assets from the same mod retain one unambiguous owner");
    }

    private static void CopiedTextureAmbiguityAndReferencePriority()
    {
        Reset();
        var identity = new SpriteIdentity();
        Sprite source = Image(new Texture2D(2, 2));
        source.texture.Pixels[0] = new Color32 { r = 12, g = 34, b = 56, a = 78 };
        LoadedMod alpha = Mod("alpha");
        alpha.Sprites["source"] = source;
        Sprite copied = Image(CopyTexture(source.texture));
        Owner(identity, copied, "alpha", "alpha display");

        Mod("beta").Textures["duplicate-content"] = CopyTexture(source.texture);
        Unknown(identity, copied);

        Reset();
        identity = new SpriteIdentity();
        Texture2D exactTexture = CopyTexture(source.texture);
        alpha = Mod("alpha");
        alpha.Textures["exact"] = exactTexture;
        Mod("beta").Sprites["signature-collision"] = Image(CopyTexture(source.texture));
        Owner(identity, Image(exactTexture), "alpha", "alpha display");
    }

    private static void SignatureIndexTracksCurrentAssetsAndCachesPixels()
    {
        Reset();
        var identity = new SpriteIdentity();
        Sprite source = Image(new Texture2D(2, 3));
        LoadedMod alpha = Mod("alpha");
        alpha.Sprites["source"] = source;
        Sprite copied = Image(CopyTexture(source.texture));
        Owner(identity, copied, "alpha", "alpha display");

        alpha.IsEnabled = false;
        Unknown(identity, copied);
        alpha.IsEnabled = true;
        Owner(identity, copied, "alpha", "alpha display");

        var beta = Mod("beta");
        beta.Textures["late-copy"] = CopyTexture(source.texture);
        Unknown(identity, copied);
        beta.Textures.Clear();
        Owner(identity, copied, "alpha", "alpha display");

        int originalReads = source.texture.PixelReads;
        identity.Clear();
        Owner(identity, copied, "alpha", "alpha display");
        Check(source.texture.PixelReads == originalReads + 1,
            "Clear discards the prior signature index and its weak texture cache");
    }

    private static void UnreadableAndDimensionMismatchedTexturesStayUnknown()
    {
        Reset();
        var identity = new SpriteIdentity();
        Sprite source = Image(new Texture2D(2, 2));
        LoadedMod alpha = Mod("alpha");
        alpha.Sprites["source"] = source;

        Texture2D unreadable = CopyTexture(source.texture);
        unreadable.Unreadable = true;
        Sprite unreadableTarget = Image(unreadable);
        Unknown(identity, unreadableTarget);
        Unknown(identity, unreadableTarget);
        Check(unreadable.SampleReads == 0 && unreadable.PixelReads == 0,
            "unreadable dynamic targets are rejected before any CPU pixel read");
        alpha.Sprites.Clear();
        alpha.Sprites["unreadable-source"] = Image(unreadable);
        Sprite readableClone = Image(CopyTexture(source.texture));
        Unknown(identity, readableClone);
        int sourceReads = unreadable.SampleReads;
        Unknown(identity, readableClone);
        Check(unreadable.SampleReads == sourceReads,
            "unreadable registered assets are skipped and their failed signature is cached");

        alpha.Sprites.Clear();
        var differentShape = new Texture2D(1, 4);
        differentShape.Pixels = (Color32[])source.texture.Pixels.Clone();
        alpha.Sprites["different-shape"] = Image(differentShape);
        Unknown(identity, Image(CopyTexture(source.texture)));
    }

    private static void ExactSpriteTakesPriorityOverSharedTexture()
    {
        Reset();
        var identity = new SpriteIdentity();
        Sprite image = Image();
        LoadedMod alpha = Mod("alpha");
        alpha.PaperSprites["portrait"] = image;
        Mod("beta").Textures["shared"] = image.texture;
        Owner(identity, image, "alpha", "alpha display");
        alpha.PaperSprites.Clear();
        Owner(identity, image, "beta", "beta display");
    }

    private static void OwnershipIsIndependentOfCachedKeys()
    {
        Reset();
        var identity = new SpriteIdentity();
        Sprite image = Image();
        LoadedMod alpha = Mod("alpha");
        alpha.Sprites["original"] = image;
        string oldKey = identity.Get(image);
        Check(oldKey == "mod:alpha:original", "Existing exact Sprite key must stay compatible.");
        Mod("beta").Sprites["shared"] = image;
        Unknown(identity, image);
        Check(identity.Get(image) == oldKey, "Ownership queries must not modify the cached image key.");
        alpha.IsEnabled = false;
        Owner(identity, image, "beta", "beta display");
        Check(identity.Get(image) == oldKey, "Owner changes must not alter existing cached keys.");
        identity.Clear();
        Check(identity.Get(image) == "mod:beta:shared", "Clear must retain its existing key-cache behavior.");

        Reset();
        Sprite paper = Image();
        Mod("paper-mod").PaperSprites["paper"] = paper;
        Check(identity.Get(paper) == "paper:paper-mod:paper", "Existing paper key must stay compatible.");
    }

    private static void InvalidOwnersAndMissingObjectsAreRejected()
    {
        Reset();
        var identity = new SpriteIdentity();
        Sprite image = Image();
        ModLoader.RegisteredMods.Add(null);
        ModLoader.RegisteredMods.Add(new LoadedMod { Manifest = null });
        Mod(null).Sprites["invalid-id"] = image;
        Mod(" ").PaperSprites["blank-id"] = image;
        LoadedMod empty = Mod("empty");
        empty.Sprites = null;
        empty.PaperSprites = null;
        empty.Textures = null;
        Unknown(identity, image);
        Unknown(identity, null);
        Unknown(identity, new Sprite { texture = null });
        LoadedMod alpha = Mod("alpha");
        alpha.Sprites["null"] = null;
        alpha.PaperSprites["destroyed"] = new Sprite { texture = image.texture, Destroyed = true };
        alpha.Textures["null"] = null;
        Unknown(identity, image);
        image.Destroyed = true;
        alpha.Sprites["destroyed-target"] = image;
        Unknown(identity, image);
        var destroyedTexture = new Texture2D { Destroyed = true };
        alpha.Textures["destroyed-texture"] = destroyedTexture;
        Unknown(identity, Image(destroyedTexture));
    }

    private static void SamplingOnlyRejectsAndNeverEstablishesOwnership()
    {
        Reset();
        var identity = new SpriteIdentity();
        var source = new Texture2D(32, 32);
        var altered = CopyTexture(source);
        altered.Pixels[33].b = 219; // (1,1) is absent from the fixed 8-by-8 sample.
        LoadedMod alpha = Mod("alpha");
        alpha.Textures["different-inside"] = altered;
        Sprite copied = Image(CopyTexture(source));
        Unknown(identity, copied);
        Check(altered.BlockPixels == altered.Pixels.Length,
            "equal sparse samples must still compare every pixel before rejecting a changed interior");
        alpha.Textures["exact"] = source;
        Owner(identity, copied, "alpha", "alpha display");
        Mod("beta").Textures["same-content"] = CopyTexture(source);
        Unknown(identity, copied);
        Check(source.WholeReads == 0 && altered.WholeReads == 0 && copied.texture.WholeReads == 0,
            "ownership never allocates a full GetPixels32 buffer");
    }

    private static void PixelWorkIsBoundedAndResumesOnLaterFrames()
    {
        Reset();
        var identity = new SpriteIdentity();
        var source = new Texture2D(128, 256);
        Mod("alpha").Textures["large"] = source;
        Sprite copied = Image(CopyTexture(source));
        string id, name;
        Check(!identity.TryGetOwner(copied, out id, out name) && identity.IsOwnerLookupPending,
            "a large pair must defer completion beyond the arrival frame");
        int firstFrameReads = Texture2D.FrameReadPixels;
        Check(firstFrameReads <= 16384, "first frame has a fixed pixel limit");
        for (int i = 0; i < 8; i++) identity.TryGetOwner(copied, out id, out name);
        Check(Texture2D.FrameReadPixels == firstFrameReads,
            "bind, probe and button calls share the same exhausted frame budget");
        Owner(identity, copied, "alpha", "alpha display");
        Check(source.LargestBlock <= 4096 && copied.texture.LargestBlock <= 4096,
            "temporary pixel allocations stay below one 4096-pixel block");
        Check(source.BlockPixels == source.Pixels.Length && copied.texture.BlockPixels == copied.texture.Pixels.Length,
            "resuming a large signature visits each pixel exactly once");
        long oldReads = source.BlockPixels + copied.texture.BlockPixels;
        Owner(identity, copied, "alpha", "alpha display");
        Check(source.BlockPixels + copied.texture.BlockPixels == oldReads, "completed lookups reuse full signatures");
    }

    private static void CandidateWorkIsBoundedEvenForCachedSamples()
    {
        Reset();
        var identity = new SpriteIdentity();
        LoadedMod alpha = Mod("alpha");
        Texture2D wanted = null;
        for (int i = 0; i < 150; i++)
        {
            var texture = new Texture2D(16, 16);
            texture.Pixels[0].r = (byte)i;
            alpha.Textures[i.ToString()] = texture;
            wanted = texture;
        }
        Sprite copied = Image(CopyTexture(wanted));
        string id, name;
        Check(!identity.TryGetOwner(copied, out id, out name) && identity.IsOwnerLookupPending,
            "a large candidate set spans frames even when each sample is inexpensive");
        Check(Texture2D.FrameReadPixels <= 65 * 64, "at most 64 candidate samples run in the first frame");
        Owner(identity, copied, "alpha", "alpha display");
        long fullPixels = 0;
        foreach (Texture2D texture in alpha.Textures.Values) fullPixels += texture.BlockPixels;
        Check(fullPixels == wanted.Pixels.Length, "sample mismatches avoid full reads of unrelated portraits");
        alpha.Manifest.Name = "Renamed pack";
        Texture2D.BeginFrame();
        Check(!identity.TryGetOwner(copied, out id, out name) && identity.IsOwnerLookupPending,
            "cached samples cannot bypass the hard 64-candidate step limit");
        Owner(identity, copied, "alpha", "Renamed pack");
    }

    private static void PendingOwnershipTracksRegistrationAndCancellation()
    {
        Reset();
        var identity = new SpriteIdentity();
        var source = new Texture2D(128, 256);
        LoadedMod alpha = Mod("alpha");
        alpha.Textures["source"] = source;
        Sprite copied = Image(CopyTexture(source));
        string id, name;
        identity.TryGetOwner(copied, out id, out name);
        Check(identity.IsOwnerLookupPending, "large lookup has work to cancel");
        Mod("beta").Textures["new-owner"] = CopyTexture(source);
        Unknown(identity, copied);
        ModLoader.RegisteredMods.RemoveAt(1);
        Texture2D.BeginFrame();
        identity.Clear();
        identity.TryGetOwner(copied, out id, out name);
        Check(identity.IsOwnerLookupPending, "Clear rebuilds prior signatures incrementally");
        identity.Clear();
        Check(!identity.IsOwnerLookupPending, "Clear releases the pending hash job");
        Owner(identity, copied, "alpha", "alpha display");

        // Same count and key, different registered texture: no stale completed owner.
        alpha.Textures["source"] = new Texture2D(128, 256);
        Unknown(identity, copied);
        alpha.Textures["source"] = source;
        Owner(identity, copied, "alpha", "alpha display");

        var another = Image(CopyTexture(source));
        identity.Clear();
        Texture2D.BeginFrame();
        identity.TryGetOwner(another, out id, out name);
        another.Destroyed = true;
        Unknown(identity, another);
        Check(!identity.IsOwnerLookupPending, "destroyed sprites cancel pending hash work");
        Owner(identity, copied, "alpha", "alpha display");
    }

    private static void HashesCoverWideTexturesInRowOrder()
    {
        Reset();
        var identity = new SpriteIdentity();
        var source = new Texture2D(5001, 3);
        source.Pixels[4096].g = 113;
        source.Pixels[10001].b = 221;
        Mod("wide").Textures["source"] = source;
        Sprite copied = Image(CopyTexture(source));
        Owner(identity, copied, "wide", "wide display");
        Check(source.LargestBlock <= 4096 && source.BlockPixels == source.Pixels.Length,
            "textures wider than one block preserve row order without large allocations");
    }

    private static void ByteColorsRoundTripExactly()
    {
        bool exact = true;
        for (int i = 0; i < 256; i++)
        {
            var before = new Color32 { r = (byte)i, g = (byte)(255-i), b = (byte)i, a = (byte)i };
            Color32 after = (Color)before;
            exact &= before.r == after.r && before.g == after.g && before.b == after.b && before.a == after.a;
        }
        Check(exact, "RGBA byte values survive the controlled Color-to-Color32 boundary");
    }

    private static void TextureReadArgumentFailuresStayLocal()
    {
        Reset();
        var identity = new SpriteIdentity();
        var source = new Texture2D(32, 32);
        LoadedMod alpha = Mod("alpha");
        alpha.Textures["source"] = source;
        Sprite sampleFailure = Image(CopyTexture(source));
        sampleFailure.texture.ThrowSampleArgument = true;
        Unknown(identity, sampleFailure);
        Check(sampleFailure.texture.SampleReads == 1,
            "ArgumentException from a readable-flag target sample is isolated");
        Unknown(identity, sampleFailure);
        Check(sampleFailure.texture.SampleReads == 1, "failed samples do not throw again on every probe");

        Sprite blockFailure = Image(CopyTexture(source));
        blockFailure.texture.ThrowBlockArgument = true;
        Unknown(identity, blockFailure);
        Check(blockFailure.texture.PixelReads == 1,
            "ArgumentException during a target full hash is isolated");
        source.ThrowBlockArgument = true;
        Unknown(identity, Image(CopyTexture(source)));
        Check(source.PixelReads == 1, "a registered candidate's block failure stays local");
        source.ThrowBlockArgument = false;
        source.updateCount++;
        Owner(identity, Image(CopyTexture(source)), "alpha", "alpha display");

        source.Unreadable = true;
        Sprite exact = Image(source);
        alpha.Sprites["exact-dynamic"] = exact;
        long reads = source.SampleReads + source.PixelReads;
        Owner(identity, exact, "alpha", "alpha display");
        Check(source.SampleReads + source.PixelReads == reads,
            "unreadable registered objects still resolve through references without reading pixels");
    }

    private static void PendingWorkReusesRegistrationUntilRefresh()
    {
        Reset();
        var identity = new SpriteIdentity();
        var source = new Texture2D(256, 512);
        LoadedMod alpha = Mod("alpha");
        alpha.Textures["source"] = source;
        Sprite copied = Image(CopyTexture(source));
        string id, name;
        identity.TryGetOwner(copied, out id, out name);
        int probes = ModLoader.Reads;
        for (int frame = 0; frame < 3; frame++)
        {
            Texture2D.BeginFrame();
            identity.TryGetOwner(copied, out id, out name);
        }
        Check(identity.IsOwnerLookupPending && ModLoader.Reads == probes,
            "pending frames advance bounded pixels without rebuilding the mod registry snapshot");

        Mod("beta").Sprites["exact"] = copied;
        Check(identity.TryGetOwner(copied, out id, out name, true) && id == "beta",
            "explicit action refresh immediately observes a new authoritative registration");
        Check(!identity.IsOwnerLookupPending, "exact ownership cancels the obsolete partial hash");

        Reset();
        identity = new SpriteIdentity();
        alpha = Mod("alpha");
        alpha.Textures["source"] = source;
        copied = Image(CopyTexture(source));
        identity.TryGetOwner(copied, out id, out name);
        probes = ModLoader.Reads;
        Time.unscaledTime += 1.1f;
        Texture2D.BeginFrame();
        identity.TryGetOwner(copied, out id, out name);
        Check(ModLoader.Reads == probes + 1, "long-running work periodically checks registration changes");

        // Completion must revalidate even if the next periodic check is not due.
        Mod("collision").Textures["same-content"] = CopyTexture(source);
        Unknown(identity, copied);
    }

    private static void TextureUpdatesInvalidateOwnershipAndPartialHashes()
    {
        Reset();
        var identity = new SpriteIdentity();
        var source = new Texture2D(128, 256);
        LoadedMod alpha = Mod("alpha");
        alpha.Textures["source"] = source;
        Sprite copied = Image(CopyTexture(source));
        string id, name;
        identity.TryGetOwner(copied, out id, out name);
        Check(identity.IsOwnerLookupPending, "target hash is incomplete before the dynamic update");
        copied.texture.Pixels[33].g = 137; // Outside the sample and inside the first hash block.
        copied.texture.updateCount++;
        Unknown(identity, copied);
        source.Pixels[33].g = 137;
        source.updateCount++;
        Owner(identity, copied, "alpha", "alpha display");

        source.Pixels[34].b = 219;
        source.updateCount++;
        Unknown(identity, copied);
        copied.texture.Pixels[34].b = 219;
        copied.texture.updateCount++;
        Owner(identity, copied, "alpha", "alpha display");

        copied.texture.Unreadable = true;
        int reads = copied.texture.SampleReads + copied.texture.PixelReads;
        Unknown(identity, copied);
        Check(copied.texture.SampleReads + copied.texture.PixelReads == reads,
            "becoming unreadable invalidates a completed result without throwing or reading pixels");
        copied.texture.Unreadable = false;
        Owner(identity, copied, "alpha", "alpha display");

        // Change a source already partway through its own hash, not the target's.
        identity.Clear();
        while (source.BlockPixels > 0) { source.BlockPixels = 0; }
        Texture2D.BeginFrame();
        identity.TryGetOwner(copied, out id, out name);
        for (int frame = 0; frame < 30 && source.BlockPixels == 0; frame++)
        {
            Texture2D.BeginFrame();
            identity.TryGetOwner(copied, out id, out name);
        }
        Check(source.BlockPixels > 0 && identity.IsOwnerLookupPending,
            "candidate hashing is incomplete before its dynamic update");
        source.Pixels[33].r ^= 1;
        source.updateCount++;
        Unknown(identity, copied);
    }
}
