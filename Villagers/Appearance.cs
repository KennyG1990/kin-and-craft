using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;

namespace VillageSample
{
    // #247. Only the speaker gets this description. Other actors cannot infer
    // what a mask or head covering hides. Keep the source codes out of speech.
    internal sealed record Appearance(string Fingerprint, string Hair, string Features, string Outfit, string Preference)
    {
        // Approximate names from the installed 1.22.7 hair and iris texture swatches.
        static string HairColor(string code) => code switch
        {
            "eerieblack" => "black",
            "oldburgundy" or "liver" or "palatinatepurple" or "darkpurple" => "dark brown",
            "cordovan" or "rosewood" => "reddish brown",
            "russet" => "brown",
            "aged" or "silverchalice" => "gray",
            "slategray" => "dark gray",
            "lightgray" => "silver",
            "indigodye" or "mossgreen" => "brownish gray",
            "heliotropegray" => "sandy gray",
            "ecru" or "wheat" => "pale blond",
            "sanddune" or "harvestgold" => "golden blond",
            _ => null
        };

        static string Iris(string code) => code switch
        {
            "iris-1" or "iris-2" or "iris-18" => "blue-gray",
            "iris-3" or "iris-4" or "iris-22" => "blue-green",
            "iris-5" or "iris-6" or "iris-7" => "green",
            "iris-8" or "iris-9" => "olive green",
            "iris-10" or "iris-13" or "iris-14" => "brown",
            "iris-11" or "iris-12" => "hazel",
            "iris-15" or "iris-16" or "iris-17" or "iris-24" => "dark brown",
            "iris-19" or "iris-25" => "gray",
            "iris-20" or "iris-21" or "iris-23" or "iris-26" => "gray-green",
            _ => null
        };

        static readonly HashSet<string> Styles = new(
            Enumerable.Range(0, 24).Select(n => $"hair-{n:00}").Concat(new[] {
                "hair-bald-horseshoe", "hair-bald-iroquis", "hair-bald-tonsure", "hair-bald-topknot",
                "hair-long-braid1", "hair-long-braid2", "hair-long-combed", "hair-long-dreads",
                "hair-long-dreads2", "hair-long-loose", "hair-long-strands", "hair-medium-afro",
                "hair-medium-basic", "hair-medium-layered", "hair-medium-pigtails", "hair-medium-ponytail",
                "hair-medium-snood", "hair-medium-spiky", "hair-short-bangs", "hair-short-braidedup",
                "hair-short-indigenousbalding", "hair-short-sidebraids1", "hair-short-sidebuns",
                "hair-short-sideshave", "hair-short-topbun", "hair-short-trimmed"
            }));

        internal static Appearance Read(string[] slots, string[] codes, string version, bool likesHair)
        {
            if (version != "1.22.7" || slots == null || codes == null || slots.Length != codes.Length ||
                slots.Length == 0) return null;
            var parts = new Dictionary<string, string>(StringComparer.Ordinal);
            for (int i = 0; i < slots.Length; i++)
                if (string.IsNullOrWhiteSpace(slots[i]) || !parts.TryAdd(slots[i], codes[i])) return null;

            string Part(string key) => parts.GetValueOrDefault(key);
            var ordered = parts.OrderBy(p => p.Key, StringComparer.Ordinal).ToArray();
            string fingerprint = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(
                new { vocabulary = 1, version, ordered })));
            var style = Part("hair-base");
            string color = Styles.Contains(style) ? HairColor(Part("haircolor")) : null;
            string hair = color != null ? $"My hair is {color}." : null;
            if (style == "hair-bald-none" && Part("hair-base2") == "nothing" && Part("hair-base3") == "nothing")
                hair = "I am bald.";
            string opinion = likesHair && color != null ? $"I like my {color} hair." : null;
            var features = new List<string>();
            if (Iris(Part("iris")) is string eyes) features.Add($"My eyes are {eyes}.");
            if (Part("faceextra") is "faceextra-freckles1" or "faceextra-freckles2" or "faceextra-freckles3")
                features.Add("I have freckles.");
            if (Part("scar") == "scar-normal1") features.Add("I have a facial scar.");
            if (Part("beard") is "beard-full1" or "beard-full2" or "beard-full3" or "beard-full4" or
                "beard-full5" or "beard-full6" or "beard-full7" or "beard-full8") features.Add("I have a full beard.");

            var clothes = new List<string>();
            if (Part("face") is "face-fullmask" or "face-mask") clothes.Add("I am wearing a face covering.");
            if (Part("head") is "head-innkeeper" or "head-tailor" or "head-peasant1" or "head-peasant2" or
                "head-winter1" or "head-winter2" or "head-straw" or "head-barber" or "head-musician")
                clothes.Add("I am wearing a hat.");
            if (Part("hand") is "hand-gloves" or "hand-winter1" or "hand-winter2")
                clothes.Add("I am wearing gloves.");
            return new Appearance(fingerprint, hair, string.Join(" ", features), string.Join(" ", clothes), opinion);
        }
    }
}
