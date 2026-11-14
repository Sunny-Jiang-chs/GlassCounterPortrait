using System;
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

    private static void Reset() { ModLoader.RegisteredMods.Clear(); }

    private static void Owner(SpriteIdentity identity, Sprite image, string id, string name)
    {
        string actualId, actualName;
        Check(identity.TryGetOwner(image, out actualId, out actualName), "Expected an owner: " + id);
        Check(actualId == id, "Expected mod ID " + id + "; got " + actualId);
        Check(actualName == name, "Expected mod name " + name + "; got " + actualName);
    }

    private static void Unknown(SpriteIdentity identity, Sprite image)
    {
        string id, name;
        Check(!identity.TryGetOwner(image, out id, out name), "Unknown or ambiguous image must be rejected.");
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
        Check(unreadable.PixelReads == 1, "failed pixel reads are weakly cached rather than retried on every owner probe");
        alpha.Sprites.Clear();
        alpha.Sprites["unreadable-source"] = Image(unreadable);
        Sprite readableClone = Image(CopyTexture(source.texture));
        Unknown(identity, readableClone);
        int sourceReads = unreadable.PixelReads;
        Unknown(identity, readableClone);
        Check(unreadable.PixelReads == sourceReads,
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
}
