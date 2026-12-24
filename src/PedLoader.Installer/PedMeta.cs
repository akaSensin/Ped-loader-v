using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using CodeWalker.GameFiles;

namespace PedLoader.Installer
{
    internal static class PedMeta
    {
        private const string RootName = "CPedModelInfo__InitDataList";

        /// <summary>
        /// Detects each ped's kind (male / female / animal) and decides which metadata to use,
        /// before any pack bytes are written. Peds that cannot work are rejected here with a
        /// concrete reason instead of failing later in game.
        /// </summary>
        public static void Prepare(IEnumerable<PedDefinition> peds, IList<string> warnings)
        {
            foreach (var ped in peds)
            {
                try
                {
                    ped.SourceItem = TryLoadSourceItem(ped, warnings);
                }
                catch (Exception ex)
                {
                    ped.Error = ex.Message;
                    continue;
                }

                if (!string.IsNullOrEmpty(ped.KindHint) && string.IsNullOrEmpty(ped.DetectedKind))
                {
                    ped.DetectedKind = ped.KindHint;
                    ped.DetectionSource = "ped.ini Kind=";
                }

                if (ped.DetectedKind == "animal" && ped.SourceItem == null)
                {
                    ped.Error =
                        "This is an animal ped, but its .ymt metadata is missing or unreadable, so it cannot be " +
                        "registered. Animal peds need their original .ymt (it carries the animal skeleton, " +
                        "capsule and audio). Copy the .ymt that shipped with the mod into this folder, or set " +
                        "Kind=auto only if you know this is actually a human model.";
                    continue;
                }

                if (!ped.ProfileExplicit)
                {
                    if (ped.DetectedKind == "female") ped.Profile = "female";
                    else if (ped.DetectedKind == "male" || ped.DetectedKind == "animal") ped.Profile = "male";
                }

                if (string.IsNullOrEmpty(ped.DetectedKind))
                {
                    ped.DetectedKind = ped.Profile;
                    ped.DetectionSource = ped.ProfileExplicit
                        ? "ped.ini Profile="
                        : "default (no name or metadata hint)";
                }
            }
        }

        public static byte[] Build(IReadOnlyList<PedDefinition> peds, IList<string> warnings)
        {
            var initDatas = new XElement("InitDatas");

            foreach (var ped in peds)
            {
                // Animals must keep their own definition: the human template carries a human
                // capsule, human VFX and human voice data that break an animal rig.
                XElement item;
                if (ped.DetectedKind == "animal" && ped.SourceItem != null)
                {
                    item = new XElement(ped.SourceItem);
                    item.SetElementValue("Name", ped.Model);
                }
                else
                {
                    item = CreateBuiltInItem(ped.Model, ped.Profile);
                    if (ped.SourceItem != null)
                    {
                        if (ped.ProfileExplicit)
                        {
                            warnings.Add(ped.Model + ": ped ships its own metadata (.ymt/.meta), so the ped's own Pedtype/movement values are kept instead of Profile=" + ped.Profile + ".");
                        }
                        Merge(item, ped.SourceItem, ped.Model);
                    }
                }

                if (ped.IsStreamedGfx.HasValue)
                {
                    SetBool(item, "IsStreamedGfx", ped.IsStreamedGfx.Value);
                }

                if (!string.IsNullOrWhiteSpace(ped.Voice))
                {
                    var voiceElement = item.Elements().FirstOrDefault(e =>
                        e.Name.LocalName.Equals("PedVoiceGroup", StringComparison.OrdinalIgnoreCase));

                    if (voiceElement == null)
                    {
                        voiceElement = new XElement("PedVoiceGroup");
                        item.Add(voiceElement);
                    }

                    voiceElement.Value = ped.Voice.Trim();
                }

                initDatas.Add(item);
            }

            var document = new XDocument(
                new XElement(RootName,
                    new XElement("residentTxd", "comp_peds_generic"),
                    new XElement("residentAnims"),
                    initDatas));

            return Serialize(document);
        }

        private static XElement TryLoadSourceItem(PedDefinition ped, IList<string> warnings)
        {
            if (ped.MetaMode == "builtin") return null;

            var candidates = FindMetaCandidates(ped);
            if (candidates.Count == 0)
            {
                if (ped.MetaMode == "file")
                {
                    throw new InvalidDataException("ped.ini says Meta=file, but no peds.meta, .meta, .xml or .ymt file was found.");
                }
                return null;
            }

            var errors = new List<string>();

            foreach (var candidate in candidates)
            {
                try
                {
                    string xml = candidate.IsYmt ? ReadYmt(candidate.Path) : ReadText(candidate.Path);
                    if (string.IsNullOrWhiteSpace(xml))
                    {
                        throw new InvalidDataException("the file is empty");
                    }

                    XDocument document;
                    var readerSettings = new System.Xml.XmlReaderSettings
                    {
                        DtdProcessing = System.Xml.DtdProcessing.Prohibit,
                        XmlResolver = null
                    };
                    using (var sr = new StringReader(xml))
                    using (var xr = System.Xml.XmlReader.Create(sr, readerSettings))
                    {
                        document = XDocument.Load(xr, LoadOptions.PreserveWhitespace);
                    }
                    if (document.Root == null || document.Root.Name.LocalName != RootName)
                    {
                        throw new InvalidDataException("its root element is not " + RootName);
                    }

                    var items = document.Descendants()
                        .Where(e => e.Name.LocalName == "InitDatas")
                        .Elements()
                        .Where(e => e.Name.LocalName == "Item")
                        .ToList();

                    if (items.Count == 0)
                    {
                        throw new InvalidDataException("it contains no InitDatas/Item entries");
                    }

                    var match = items.FirstOrDefault(i =>
                        string.Equals(ChildText(i, "Name"), ped.Model, StringComparison.OrdinalIgnoreCase));
                    var selected = match ?? (items.Count == 1 ? items[0] : null);
                    if (selected == null)
                    {
                        throw new InvalidDataException(
                            "it contains " + items.Count + " ped definitions but none is named '" + ped.Model + "'");
                    }

                    var clone = new XElement(selected);
                    clone.SetElementValue("Name", ped.Model);

                    var pedType = (ChildText(clone, "Pedtype") ?? string.Empty).ToUpperInvariant();
                    if (pedType.Contains("ANIMAL"))
                    {
                        ped.DetectedKind = "animal";
                        ped.DetectionSource = "ymt metadata";
                    }
                    else if (pedType.Contains("FEMALE"))
                    {
                        ped.DetectedKind = "female";
                        ped.DetectionSource = "ymt metadata";
                    }
                    else if (pedType.Contains("MALE") || pedType.StartsWith("PLAYER_"))
                    {
                        ped.DetectedKind = "male";
                        ped.DetectionSource = "ymt metadata";
                    }

                    if (candidates.Count > 1)
                    {
                        warnings.Add(ped.Model + ": using metadata from " + Path.GetFileName(candidate.Path) +
                                     " (other candidate meta files were ignored).");
                    }

                    return clone;
                }
                catch (Exception ex)
                {
                    errors.Add(Path.GetFileName(candidate.Path) + ": " + ex.Message);
                }
            }

            var detail = string.Join("; ", errors);

            if (ped.MetaMode == "file")
            {
                throw new InvalidDataException("Could not use the ped metadata. " + detail);
            }

            warnings.Add(ped.Model + ": ignored unusable metadata (" + detail +
                         "). A built-in profile will be used.");
            return null;
        }

        private sealed class MetaCandidate
        {
            public string Path;
            public bool IsYmt;
            public int Rank;
        }

        private static List<MetaCandidate> FindMetaCandidates(PedDefinition ped)
        {
            var result = new List<MetaCandidate>();

            foreach (var file in Directory.GetFiles(ped.FolderPath, "*", SearchOption.AllDirectories))
            {
                var name = Path.GetFileName(file);
                var ext = Path.GetExtension(file).ToLowerInvariant();
                bool isExact = name.Equals("peds.meta", StringComparison.OrdinalIgnoreCase);

                if (!isExact && ext != ".meta" && ext != ".xml" && ext != ".ymt") continue;
                if (new FileInfo(file).Length == 0) continue;

                int rank = isExact ? 0 : (ext == ".ymt" ? 2 : 1);
                result.Add(new MetaCandidate { Path = file, IsYmt = ext == ".ymt", Rank = rank });
            }

            return result
                .OrderBy(c => c.Rank)
                .ThenBy(c => c.Path, StringComparer.OrdinalIgnoreCase)
                .Take(10)
                .ToList();
        }

        private static string ReadText(string path)
        {
            var bytes = File.ReadAllBytes(path);
            string text;

            if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
                text = Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2);
            else if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
                text = Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2);
            else
                text = Encoding.UTF8.GetString(bytes);

            return text.TrimStart('\uFEFF');
        }

        private static string ReadYmt(string path)
        {
            var bytes = File.ReadAllBytes(path);

            // Some packs ship the ped metadata as XML text with a .ymt extension.
            // Decode those directly so XML encoding (including UTF-16) is handled.
            if (LooksLikeXml(bytes))
            {
                return ReadText(path);
            }

            var name = Path.GetFileName(path);
            var entry = new RpfResourceFileEntry
            {
                Name = name,
                NameLower = name.ToLowerInvariant(),
                Path = name,
                FileSize = (uint)bytes.Length,
                IsEncrypted = false
            };

            byte[] payload;

            if (IsRsc7(bytes))
            {
                // A real .ymt extracted from the game keeps its 16-byte RSC7 header and a
                // deflated payload. CodeWalker's resource extractor handles that, but it
                // needs an RpfFile for the decompressor.
                using (var stream = new MemoryStream(bytes))
                using (var reader = new BinaryReader(stream))
                {
                    var rpf = new RpfFile(path, name) { StartPos = 0 };
                    payload = rpf.ExtractFileResource(entry, reader);

                    if (payload == null || payload.Length == 0)
                    {
                        throw new InvalidDataException("the RSC7 payload could not be extracted");
                    }

                    if (!string.IsNullOrEmpty(rpf.LastError))
                    {
                        bool isPso;
                        using (var psoStream = new MemoryStream(payload))
                        {
                            isPso = PsoFile.IsPSO(psoStream);
                        }
                        if (!isPso)
                        {
                            throw new InvalidDataException("it is not a PSO resource (" + rpf.LastError + ")");
                        }
                    }
                }
            }
            else
            {
                // Already-extracted PSO data.
                payload = bytes;
            }

            var file = new PedsFile();
            file.Load(payload, entry);

            if (string.IsNullOrWhiteSpace(file.Xml))
            {
                throw new InvalidDataException("it is not a readable ped metadata file");
            }

            return file.Xml;
        }

        private static bool IsRsc7(byte[] bytes)
        {
            return bytes.Length >= 16 &&
                   bytes[0] == (byte)'R' && bytes[1] == (byte)'S' &&
                   bytes[2] == (byte)'C' && bytes[3] == (byte)'7';
        }

        private static bool LooksLikeXml(byte[] bytes)
        {
            int i = 0;
            if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF) i = 3;
            else if (bytes.Length >= 2 && ((bytes[0] == 0xFF && bytes[1] == 0xFE) || (bytes[0] == 0xFE && bytes[1] == 0xFF))) return true;

            while (i < bytes.Length && (bytes[i] == (byte)' ' || bytes[i] == (byte)'\r' ||
                                        bytes[i] == (byte)'\n' || bytes[i] == (byte)'\t'))
            {
                i++;
            }

            return i < bytes.Length && bytes[i] == (byte)'<';
        }

        private static void Merge(XElement target, XElement source, string model)
        {
            foreach (var child in source.Elements())
            {
                if (child.Name.LocalName == "Name") continue;

                var existing = target.Elements().FirstOrDefault(e =>
                    e.Name.LocalName.Equals(child.Name.LocalName, StringComparison.OrdinalIgnoreCase));

                if (existing != null) existing.ReplaceWith(new XElement(child));
                else target.Add(new XElement(child));
            }

            target.SetElementValue("Name", model);
        }

        private static string ChildText(XElement parent, string name)
        {
            return parent.Elements().FirstOrDefault(e =>
                e.Name.LocalName.Equals(name, StringComparison.OrdinalIgnoreCase))?.Value;
        }

        private static void SetBool(XElement item, string name, bool value)
        {
            var element = item.Elements().FirstOrDefault(e =>
                e.Name.LocalName.Equals(name, StringComparison.OrdinalIgnoreCase));

            if (element == null)
            {
                element = new XElement(name);
                item.Add(element);
            }

            element.RemoveAttributes();
            element.RemoveNodes();
            element.SetAttributeValue("value", value ? "true" : "false");
        }

        private static XElement CreateBuiltInItem(string model, string profile)
        {
            bool female = profile.Equals("female", StringComparison.OrdinalIgnoreCase);
            string sex = female ? "female" : "male";
            string letter = female ? "f" : "m";
            string type = female ? "CIVFEMALE" : "CIVMALE";

            var item = new XElement("Item");

            void Text(string name, string value) => item.Add(new XElement(name, value));
            void Value(string name, string value) => item.Add(new XElement(name, new XAttribute("value", value)));

            Text("Name", model);
            Text("PropsName", "null");
            Text("ClipDictionaryName", "move_" + letter + "@generic");
            Text("BlendShapeFileName", "null");
            Text("ExpressionSetName", "expr_set_ambient_" + sex);
            Text("ExpressionDictionaryName", "null");
            Text("ExpressionName", "null");
            Text("Pedtype", type);
            Text("MovementClipSet", "move_" + letter + "@generic");
            Text("StrafeClipSet", "move_ped_strafing");
            Text("MovementToStrafeClipSet", "move_ped_to_strafe");
            Text("InjuredStrafeClipSet", "move_strafe_injured");
            Text("FullBodyDamageClipSet", "dam_ko");
            Text("AdditiveDamageClipSet", "dam_ad");
            Text("DefaultGestureClipSet", "ANIM_GROUP_GESTURE_" + letter.ToUpperInvariant() + "_GENERIC");
            Text("FacialClipsetGroupName", "facial_clipset_group_gen_" + sex);
            Text("DefaultVisemeClipSet", "ANIM_GROUP_VISEMES_" + letter.ToUpperInvariant() + "_LO");
            Text("SidestepClipSet", "CLIP_SET_ID_INVALID");
            Text("PoseMatcherName", "Male");
            Text("PoseMatcherProneName", "Male_prone");
            Text("GetupSetHash", "NMBS_SLOW_GETUPS");
            Text("CreatureMetadataName", "null");
            Text("DecisionMakerName", "DEFAULT");
            Text("MotionTaskDataSetName", "STANDARD_PED");
            Text("DefaultTaskDataSetName", "STANDARD_PED");
            Text("PedCapsuleName", female ? "STANDARD_FEMALE" : "STANDARD_MALE");
            foreach (var name in new[] { "PedLayoutName", "PedComponentSetName", "PedComponentClothName", "PedIKSettingsName", "TaskDataName" })
            {
                Text(name, "");
            }
            Value("IsStreamedGfx", "false");
            Value("AmbulanceShouldRespondTo", "true");
            Value("CanRideBikeWithNoHelmet", "false");
            Value("CanSpawnInCar", "true");
            Value("IsHeadBlendPed", "false");
            Value("bOnlyBulkyItemVariations", "false");
            Text("RelationshipGroup", type);
            Text("NavCapabilitiesName", "STANDARD_PED");
            Text("PerceptionInfo", "DEFAULT_PERCEPTION");
            Text("DefaultBrawlingStyle", "BS_AI");
            Text("DefaultUnarmedWeapon", "WEAPON_UNARMED");
            Text("Personality", female ? "FitnessFemale" : "Streamed_Male");
            Text("CombatInfo", "DEFAULT");
            Text("VfxInfoName", "VFXPEDINFO_HUMAN_GENERIC");
            Text("AmbientClipsForFlee", "FLEE");
            Text("Radio1", "RADIO_GENRE_PUNK");
            Text("Radio2", "RADIO_GENRE_JAZZ");
            foreach (var name in new[] { "FUpOffset", "RUpOffset", "FFrontOffset", "Stubble" })
            {
                Value(name, "0.000000");
            }
            Value("RFrontOffset", "0.147000");
            Value("MinActivationImpulse", "20.000000");
            Value("HDDist", "3.000000");
            Value("TargetingThreatModifier", "1.000000");
            Value("KilledPerceptionRangeModifer", "-1.000000");
            Text("Sexiness", "");
            Value("Age", "0");
            Value("MaxPassengersInCar", "0");
            Text("ExternallyDrivenDOFs", "");
            Text("PedVoiceGroup", "");
            Text("AnimalAudioObject", "");
            Text("AbilityType", "SAT_NONE");
            Text("ThermalBehaviour", "TB_WARM");
            Text("SuperlodType", "SLOD_HUMAN");
            Text("ScenarioPopStreamingSlot", "SCENARIO_POP_STREAMING_NORMAL");
            Text("DefaultSpawningPreference", "DSP_NORMAL");
            Value("DefaultRemoveRangeMultiplier", "1.000000");
            Value("AllowCloseSpawning", "false");

            return item;
        }

        private static byte[] Serialize(XDocument document)
        {
            var settings = new XmlWriterSettings
            {
                Encoding = new UTF8Encoding(false),
                Indent = true,
                OmitXmlDeclaration = false,
                NewLineChars = "\r\n"
            };

            using (var stream = new MemoryStream())
            {
                using (var writer = XmlWriter.Create(stream, settings))
                {
                    document.Save(writer);
                }
                return stream.ToArray();
            }
        }
    }
}
