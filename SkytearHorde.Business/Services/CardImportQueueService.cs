using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Mscc.GenerativeAI;
using Mscc.GenerativeAI.Types;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;
using SkytearHorde.Business.Detection;
using SkytearHorde.Business.Extraction;
using SkytearHorde.Business.Keywords;
using SkytearHorde.Business.Repositories;
using SkytearHorde.Business.Services.Search;
using SkytearHorde.Entities.Models.Database;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace SkytearHorde.Business.Services
{
    public class CardImportQueueService
    {
        private readonly CardImportQueueRepository _queueRepository;
        private readonly CardService _cardService;
        private readonly SettingsService _settingsService;
        private readonly IConfiguration _configuration;
        private readonly IWebHostEnvironment _webHostEnvironment;
        private readonly ILogger<CardImportQueueService> _logger;

        private const string CardTypeAlias = "Card Type";
        private static readonly IPropertyDetector AspectDetector = new ColorAspectDetector();

        public CardImportQueueService(
            CardImportQueueRepository queueRepository,
            CardService cardService,
            SettingsService settingsService,
            IConfiguration configuration,
            IWebHostEnvironment webHostEnvironment,
            ILogger<CardImportQueueService> logger)
        {
            _queueRepository = queueRepository;
            _cardService = cardService;
            _settingsService = settingsService;
            _configuration = configuration;
            _webHostEnvironment = webHostEnvironment;
            _logger = logger;
        }

        /// <summary>
        /// Resolves a configured path to an absolute one. Paths from configuration are
        /// relative to the application's content root; fully-qualified paths are used as-is.
        /// </summary>
        private string ResolveContentPath(string configuredPath)
        {
            if (string.IsNullOrWhiteSpace(configuredPath))
                return _webHostEnvironment.ContentRootPath;
            if (Path.IsPathFullyQualified(configuredPath))
                return configuredPath;
            return Path.Combine(_webHostEnvironment.ContentRootPath, configuredPath.TrimStart('/', '\\'));
        }

        /// <summary>
        /// Full pipeline: detect cards in the image, extract properties, deduplicate,
        /// check for variants, and write to the review queue.
        /// </summary>
        public async Task ProcessImageAsync(
            string imageBase64,
            int siteId,
            string sourceType,
            string? sourceUrl = null,
            string mimeType = "image/png")
        {
            var apiKey = _configuration["GeminiApiKey"] ?? string.Empty;
            var promptsRoot = ResolveContentPath(_configuration["CardImport:PromptsPath"] ?? "prompts");
            var stagingDir = ResolveContentPath(_configuration["CardImport:StagingPath"] ?? "card-staging");
            Directory.CreateDirectory(stagingDir);
            ConfigureDetectionDebug(stagingDir);

            // Step 1: Detect and normalize cards from the reveal image
            var gameConfig = LoadGameConfig(promptsRoot);
            var extractor = new CardExtractor(gameConfig.CardDetectionPrompt);
            var extractedCards = await extractor.ExtractAsync(apiKey, imageBase64, mimeType);

            if (extractedCards.Count == 0)
            {
                _logger.LogInformation("No cards detected in image from {SourceType} {SourceUrl}", sourceType, sourceUrl);
                return;
            }

            // This path (Discord/general) has no way to pair a back side, so every card is front-only.
            foreach (var card in extractedCards)
            {
                try
                {
                    var typeConfig = await DetermineCardType(card.Base64, apiKey, gameConfig);
                    if (typeConfig is null)
                    {
                        _logger.LogWarning("Could not determine card type for a detected card from {SourceType}", sourceType);
                        continue;
                    }
                    await ProcessSingleCardAsync(card.Base64, null, typeConfig, siteId, sourceType, sourceUrl, apiKey, promptsRoot, stagingDir, checkNearDuplicates: true);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Failed to process a detected card from {SourceType}", sourceType);
                }
            }
        }

        /// <summary>
        /// Manual pipeline: processes the uploaded images in order. When a card is a double-sided type
        /// (e.g. Leader), the next uploaded image is consumed as its back side rather than a separate row.
        /// </summary>
        public async Task<(int Total, int Succeeded, int Failed)> ProcessManualImagesAsync(
            IReadOnlyList<(string Base64, string MimeType)> images,
            int siteId,
            string? sourceUrl)
        {
            var apiKey = _configuration["GeminiApiKey"] ?? string.Empty;
            var promptsRoot = ResolveContentPath(_configuration["CardImport:PromptsPath"] ?? "prompts");
            var stagingDir = ResolveContentPath(_configuration["CardImport:StagingPath"] ?? "card-staging");
            Directory.CreateDirectory(stagingDir);
            ConfigureDetectionDebug(stagingDir);

            var gameConfig = LoadGameConfig(promptsRoot);
            var extractor = new CardExtractor(gameConfig.CardDetectionPrompt);

            int total = 0, succeeded = 0, failed = 0;

            async Task RunAsync(string front, string? back, CardTypeConfig typeConfig)
            {
                total++;
                try
                {
                    await ProcessSingleCardAsync(front, back, typeConfig, siteId, CardImportQueueSource.Manual, sourceUrl, apiKey, promptsRoot, stagingDir, checkNearDuplicates: false);
                    succeeded++;
                }
                catch (Exception ex)
                {
                    failed++;
                    _logger.LogError(ex, "Failed to process a manually submitted card");
                }
            }

            var i = 0;
            while (i < images.Count)
            {
                List<ExtractedCard> cards;
                try
                {
                    cards = await extractor.ExtractAsync(apiKey, images[i].Base64, images[i].MimeType);
                }
                catch (Exception ex)
                {
                    total++; failed++; i++;
                    _logger.LogError(ex, "Failed to detect cards in manual image {Index}", i - 1);
                    continue;
                }

                if (cards.Count == 0) { i++; continue; }

                // A single detected card may be a double-sided front whose back is the next uploaded image.
                if (cards.Count == 1)
                {
                    var typeConfig = await DetermineCardType(cards[0].Base64, apiKey, gameConfig);
                    if (typeConfig is null)
                    {
                        total++; failed++; i++;
                        _logger.LogWarning("Could not determine card type for manual image {Index}", i - 1);
                        continue;
                    }

                    if (typeConfig.IsDoubleSided && i + 1 < images.Count)
                    {
                        string? backBase64 = null;
                        try
                        {
                            var backCards = await extractor.ExtractAsync(apiKey, images[i + 1].Base64, images[i + 1].MimeType, typeConfig.ResizeBackSide);
                            backBase64 = backCards.FirstOrDefault()?.Base64;
                        }
                        catch (Exception ex)
                        {
                            _logger.LogError(ex, "Failed to detect the back-side card in manual image {Index}", i + 1);
                        }

                        await RunAsync(cards[0].Base64, backBase64, typeConfig);
                        i += 2;
                        continue;
                    }

                    await RunAsync(cards[0].Base64, null, typeConfig);
                    i++;
                    continue;
                }

                // Multiple cards in one image (reveal grid) — no pairing; each is its own front-only row.
                foreach (var card in cards)
                {
                    var typeConfig = await DetermineCardType(card.Base64, apiKey, gameConfig);
                    if (typeConfig is null)
                    {
                        total++; failed++;
                        _logger.LogWarning("Could not determine card type for a detected card in manual image {Index}", i);
                        continue;
                    }
                    await RunAsync(card.Base64, null, typeConfig);
                }
                i++;
            }

            return (total, succeeded, failed);
        }

        private async Task ProcessSingleCardAsync(
            string frontBase64,
            string? backBase64,
            CardTypeConfig typeConfig,
            int siteId,
            string sourceType,
            string? sourceUrl,
            string apiKey,
            string promptsRoot,
            string stagingDir,
            bool checkNearDuplicates)
        {
            // Compute the perceptual hash (kept on the row so later automated sources can dedupe against it).
            // The near-duplicate check is only applied to automated sources (Discord/Reddit reposts); manual
            // submissions are deliberate, so every chosen image is imported.
            var imageHash = ComputeDHash(frontBase64);
            if (checkNearDuplicates && _queueRepository.HashExists(siteId, imageHash))
            {
                _logger.LogInformation("Skipping near-duplicate card image (hash {Hash})", imageHash);
                return;
            }

            // Extract front properties.
            var extractedData = await ExtractProperties(frontBase64, apiKey, promptsRoot, typeConfig.PromptFile, typeConfig.Properties);

            // For a double-sided card with a paired back image, read the back side with its own prompt
            // and property set and merge the result into the same card's data.
            var hasBackSide = typeConfig.IsDoubleSided && backBase64 != null;
            if (hasBackSide)
            {
                var backPromptFile = string.IsNullOrWhiteSpace(typeConfig.BackSidePromptFile) ? typeConfig.PromptFile : typeConfig.BackSidePromptFile;
                var backData = await ExtractProperties(backBase64!, apiKey, promptsRoot, backPromptFile!, typeConfig.BackSideProperties);
                foreach (var kv in backData)
                    extractedData[kv.Key] = kv.Value;
            }

            InsertQueueItem(frontBase64, hasBackSide ? backBase64 : null, imageHash, extractedData, siteId, sourceType, sourceUrl, stagingDir);
        }

        /// <summary>
        /// Queues a card whose properties were already read outside the AI pipeline (e.g. by Claude),
        /// so no detection or extraction call is made. Returns the queue status it landed in.
        /// </summary>
        public string QueuePreExtractedCard(
            string frontBase64,
            string? backBase64,
            Dictionary<string, string> extractedData,
            int siteId,
            string? sourceUrl)
        {
            var stagingDir = ResolveContentPath(_configuration["CardImport:StagingPath"] ?? "card-staging");
            Directory.CreateDirectory(stagingDir);

            return InsertQueueItem(frontBase64, backBase64, ComputeDHash(frontBase64), extractedData, siteId, CardImportQueueSource.Manual, sourceUrl, stagingDir);
        }

        private string InsertQueueItem(
            string frontBase64,
            string? backBase64,
            string imageHash,
            Dictionary<string, string> extractedData,
            int siteId,
            string sourceType,
            string? sourceUrl,
            string stagingDir)
        {
            string? backImagePath = null;
            if (backBase64 != null)
            {
                var backFileName = $"{DateTime.UtcNow:yyyyMMddHHmmss}_{Guid.NewGuid():N}_back.png";
                backImagePath = Path.Combine(stagingDir, backFileName);
                File.WriteAllBytes(backImagePath, Convert.FromBase64String(backBase64));
            }

            // Determine status — check if a card with this name already exists.
            var status = CardImportQueueStatus.Pending;
            int? potentialDuplicateId = null;

            if (extractedData.TryGetValue("Name", out var cardName) && !string.IsNullOrWhiteSpace(cardName))
            {
                if (extractedData.TryGetValue("Subname", out var subname) && !string.IsNullOrWhiteSpace(subname))
                    cardName = $"{cardName}, {subname}";

                var (baseId, _) = FindPotentialBaseCard(siteId, cardName);
                if (baseId.HasValue)
                {
                    status = CardImportQueueStatus.PotentialVariant;
                    potentialDuplicateId = baseId;
                }
            }

            // Save front image to staging directory.
            var fileName = $"{DateTime.UtcNow:yyyyMMddHHmmss}_{Guid.NewGuid():N}.png";
            var imagePath = Path.Combine(stagingDir, fileName);
            File.WriteAllBytes(imagePath, Convert.FromBase64String(frontBase64));

            _queueRepository.Insert(new CardImportQueueDBModel
            {
                SiteId = siteId,
                ExtractedData = JsonSerializer.Serialize(extractedData),
                Status = status,
                SourceType = sourceType,
                SourceUrl = sourceUrl,
                ImagePath = imagePath,
                BackImagePath = backImagePath,
                ImageHash = imageHash,
                PotentialDuplicateId = potentialDuplicateId,
                CreatedAt = DateTime.UtcNow
            });

            _logger.LogInformation("Queued card '{CardName}' with status {Status}", cardName, status);
            return status;
        }

        /// <summary>Identifies the card type from the image via the initial prompt; null when unrecognized.</summary>
        private async Task<CardTypeConfig?> DetermineCardType(string imageBase64, string apiKey, GameConfig gameConfig)
        {
            var googleAI = new GoogleAI(apiKey: apiKey);
            var model = googleAI.GenerativeModel(model: Model.GeminiFlashLiteLatest);

            var typeRequest = new GenerateContentRequest(gameConfig.InitialPrompt);
            typeRequest.AddPart(new InlineData { Data = imageBase64, MimeType = "image/png" });
            var typeResponse = await model.GenerateContent(typeRequest);
            var typeName = typeResponse?.Text?.Trim() ?? string.Empty;

            return gameConfig.Types.FirstOrDefault(t => t.Type.Equals(typeName, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>
        /// Extracts a card side's properties: AI-reads the given property set with the given prompt, then
        /// applies mappings, constants, crop-region detectors, TitleCase and Split. Templated fields are
        /// excluded (computed on approval). Works for either the front or the back side.
        /// </summary>
        private async Task<Dictionary<string, string>> ExtractProperties(
            string imageBase64,
            string apiKey,
            string promptsRoot,
            string promptFile,
            IReadOnlyList<CardPropertyConfig> props)
        {
            var googleAI = new GoogleAI(apiKey: apiKey);
            var model = googleAI.GenerativeModel(model: Model.GeminiFlashLiteLatest);
            var aiProps = props.Where(p => p.Constant == null && p.CropRegion == null && string.IsNullOrEmpty(p.Templated)).ToList();
            var generationConfig = new GenerationConfig { ResponseMimeType = "application/json" };
            if (aiProps.Count > 0)
                generationConfig.ResponseJsonSchema = BuildResponseSchema(aiProps);

            var promptTemplate = File.ReadAllText(Path.Combine(promptsRoot, _settingsService.GetSiteSettings().AIPromptFolder, promptFile));
            var propertiesBuilder = new StringBuilder();
            foreach (var prop in aiProps)
                propertiesBuilder.AppendLine($"- \"{prop.Alias}\": {prop.Description}");
            propertiesBuilder.AppendLine("Use every quoted key exactly as written, including spaces and any _multiple suffix.");
            var prompt = promptTemplate.Replace("{properties}", propertiesBuilder.ToString());

            var request = new GenerateContentRequest(prompt);
            request.GenerationConfig = generationConfig;
            request.AddPart(new InlineData { Data = imageBase64, MimeType = "image/png" });
            var response = await model.GenerateContent(request);

            var aiOutput = JsonSerializer.Deserialize<Dictionary<string, string>>(response?.Text ?? "{}") ?? [];
            var aliases = props.Select(p => p.Alias).ToList();
            var result = new Dictionary<string, string>();
            foreach (var (key, value) in aiOutput)
            {
                var alias = AiPropertyKeyMatcher.FindAlias(key, aliases);
                if (alias is null)
                    _logger.LogWarning("Ignoring AI property '{Key}' that matches no configured alias", key);
                else
                    result[alias] = value;
            }

            // Apply value mappings to the AI output (case-insensitive exact match on "from").
            foreach (var prop in props.Where(p => p.Mapping is { Count: > 0 }))
            {
                if (result.TryGetValue(prop.Alias, out var val) && !string.IsNullOrWhiteSpace(val))
                {
                    var mapped = prop.Mapping!.FirstOrDefault(m => m.From.Equals(val, StringComparison.OrdinalIgnoreCase));
                    if (mapped is not null) result[prop.Alias] = mapped.To;
                }
            }

            // Apply constants
            foreach (var prop in props.Where(p => p.Constant.HasValue))
                result[prop.Alias] = prop.Constant!.Value.ToString();

            // Crop-region properties: use local detectors
            foreach (var prop in props.Where(p => p.CropRegion != null && p.Constant == null))
            {
                var croppedBase64 = CropImageToBase64(imageBase64, prop.CropRegion!);
                if (prop.Alias == "Aspects_multiple")
                {
                    var detected = AspectDetector.Detect(croppedBase64);
                    if (detected != null) result[prop.Alias] = detected;
                }
            }

            // Post-process: TitleCase and Split
            foreach (var prop in props.Where(p => p.ToTitleCase))
            {
                if (result.TryGetValue(prop.Alias, out var val) && !string.IsNullOrWhiteSpace(val))
                    result[prop.Alias] = CultureInfo.CurrentCulture.TextInfo.ToTitleCase(val.ToLower());
            }
            foreach (var prop in props.Where(p => !string.IsNullOrWhiteSpace(p.Split)))
            {
                if (result.TryGetValue(prop.Alias, out var val))
                    result[prop.Alias] = string.Join(",", val.Split(prop.Split!)
                        .Select(s => CultureInfo.CurrentCulture.TextInfo.ToTitleCase(s.Trim().ToLower())));
            }

            return result;
        }

        /// <summary>
        /// Returns the aliases of the read-only, templated fields for a given card type.
        /// These are computed on approval rather than read by the AI.
        /// </summary>
        public IReadOnlyList<string> GetTemplatedFields(string? cardType)
        {
            if (string.IsNullOrWhiteSpace(cardType)) return [];

            var typeConfig = FindTypeConfig(cardType);
            if (typeConfig is null) return [];

            return typeConfig.AllProperties
                .Where(p => !string.IsNullOrEmpty(p.Templated))
                .Select(p => p.Alias)
                .ToList();
        }

        /// <summary>
        /// Computes the templated fields for the card and merges them into a copy of the supplied data.
        /// Tokens: {set} or {expansion} = the set short code; {prop:Alias} or {prop:Alias:Format} = another field's value.
        /// </summary>
        public Dictionary<string, string> ApplyTemplates(IDictionary<string, string> data, string setShortCode)
        {
            var result = new Dictionary<string, string>(data, StringComparer.Ordinal);
            if (!TryGetIgnoreCase(result, CardTypeAlias, out var cardType)) return result;

            var typeConfig = FindTypeConfig(cardType);
            if (typeConfig is null) return result;

            foreach (var prop in typeConfig.AllProperties.Where(p => !string.IsNullOrEmpty(p.Templated)))
                result[prop.Alias] = ResolveTemplate(prop.Templated!, result, setShortCode);

            return result;
        }

        private static readonly Regex TemplateTokenRegex = new(@"\{([^}]+)\}", RegexOptions.Compiled);

        private static string ResolveTemplate(string template, IDictionary<string, string> data, string setShortCode)
        {
            return TemplateTokenRegex.Replace(template, match =>
            {
                var token = match.Groups[1].Value.Trim();

                if (token.Equals("set", StringComparison.OrdinalIgnoreCase) ||
                    token.Equals("expansion", StringComparison.OrdinalIgnoreCase))
                    return setShortCode;

                if (token.StartsWith("prop:", StringComparison.OrdinalIgnoreCase))
                {
                    var rest = token["prop:".Length..];
                    var parts = rest.Split(':', 2);
                    var alias = parts[0].Trim();
                    var format = parts.Length > 1 ? parts[1].Trim() : null;

                    TryGetIgnoreCase(data, alias, out var value);
                    value ??= string.Empty;

                    if (!string.IsNullOrEmpty(format))
                    {
                        if (long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number))
                            return number.ToString(format, CultureInfo.InvariantCulture);
                        try { return string.Format(CultureInfo.InvariantCulture, "{0:" + format + "}", value); }
                        catch (FormatException) { return value; }
                    }
                    return value;
                }

                // Unknown token — leave it untouched.
                return match.Value;
            });
        }

        private CardTypeConfig? FindTypeConfig(string cardType)
        {
            return LoadDefaultGameConfig().Types.FirstOrDefault(t =>
                t.Type.Equals(cardType, StringComparison.OrdinalIgnoreCase) ||
                t.Properties.Any(p => p.Alias.Equals(CardTypeAlias, StringComparison.OrdinalIgnoreCase)
                    && p.Constant?.ToString().Equals(cardType, StringComparison.OrdinalIgnoreCase) == true));
        }

        public KeywordDetectionConfig? GetKeywordDetectionConfig() => LoadDefaultGameConfig().KeywordDetection;

        private GameConfig LoadDefaultGameConfig()
        {
            var promptsRoot = ResolveContentPath(_configuration["CardImport:PromptsPath"] ?? "prompts");
            return LoadGameConfig(promptsRoot);
        }

        // When CardImport:DebugDetection is true, card detection writes edge/contour debug images to a
        // "detection-debug" folder next to the staging directory. Off by default.
        private void ConfigureDetectionDebug(string stagingDir)
        {
            var enabled = bool.TryParse(_configuration["CardImport:DebugDetection"], out var d) && d;
            CardDetector.DebugOutputDirectory = enabled ? Path.Combine(stagingDir, "detection-debug") : null;
        }

        private const string BackImageKey = "back_image_base64";

        // Control keys in a preset variant's properties that are not editable card fields.
        private static bool IsControlKey(string key) =>
            key.Equals("VariantTypeId", StringComparison.OrdinalIgnoreCase) ||
            key.Equals("image_base64", StringComparison.OrdinalIgnoreCase) ||
            key.Equals(BackImageKey, StringComparison.OrdinalIgnoreCase);

        /// <summary>True when the given preset variant declares a back image slot (back_image_base64).</summary>
        public bool VariantSupportsBackImage(int? variantTypeId)
        {
            var variant = FindPresetVariant(variantTypeId);

            return variant is not null &&
                   variant.Properties.Keys.Any(k => k.Equals(BackImageKey, StringComparison.OrdinalIgnoreCase));
        }

        // A preset field whose configured value starts with '{' is a template computed on approval.
        private static bool IsTemplatedValue(string? value) =>
            !string.IsNullOrEmpty(value) && value.TrimStart().StartsWith('{');

        /// <summary>
        /// Reads a preset variant's VariantTypeId. An explicitly empty (or null) id means the variant
        /// is the set's base printing rather than a real variant type; a missing key is invalid config.
        /// </summary>
        private static bool TryGetVariantTypeId(PresetVariantConfig variant, out int? variantTypeId)
        {
            variantTypeId = null;
            if (!variant.Properties.TryGetValue("VariantTypeId", out var raw)) return false;
            if (string.IsNullOrWhiteSpace(raw)) return true;

            if (!int.TryParse(raw, out var id)) return false;

            variantTypeId = id;
            return true;
        }

        private PresetVariantConfig? FindPresetVariant(int? variantTypeId)
        {
            return LoadDefaultGameConfig().Presets
                .SelectMany(p => p.Variants)
                .FirstOrDefault(v => TryGetVariantTypeId(v, out var id) && id == variantTypeId);
        }

        /// <summary>
        /// Returns the variant presets configured in Config.json. A preset groups one or more variants
        /// (e.g. normal + foil) that are all created together on approval. Each variant exposes its
        /// variant type id (matched against Variant.InternalID), a display name, and its fields with a
        /// flag marking the read-only templated ones (computed on approval).
        /// A variant with an empty variant type id is the set's base printing, which is what a
        /// reprint of an existing card needs.
        /// </summary>
        public IReadOnlyList<ImportPreset> GetPresets()
        {
            var config = LoadDefaultGameConfig();
            var presets = new List<ImportPreset>();

            foreach (var preset in config.Presets)
            {
                var variants = new List<ImportPresetVariant>();
                foreach (var variant in preset.Variants)
                {
                    if (!TryGetVariantTypeId(variant, out var variantTypeId))
                        continue;

                    variant.Properties.TryGetValue("Name", out var name);
                    // "Name" is not an editable field for variants — the variant is always named after
                    // the preset variant itself (e.g. "Organized play foil"), so it is excluded here.
                    var fields = variant.Properties
                        .Where(kv => !IsControlKey(kv.Key)
                                  && !kv.Key.Equals("Name", StringComparison.OrdinalIgnoreCase))
                        .Select(kv => new ImportPresetField
                        {
                            Alias = kv.Key,
                            Templated = IsTemplatedValue(kv.Value)
                        })
                        .ToList();

                    variants.Add(new ImportPresetVariant
                    {
                        VariantTypeId = variantTypeId,
                        Name = string.IsNullOrWhiteSpace(name)
                            ? (variantTypeId is null ? "Base printing" : $"Variant {variantTypeId}")
                            : name,
                        Fields = fields
                    });
                }

                if (variants.Count > 0)
                    presets.Add(new ImportPreset { Name = preset.Name, Id = preset.Id, Variants = variants });
            }

            return presets;
        }

        /// <summary>
        /// Builds the final property set for a single preset variant: editable fields take the supplied
        /// values (autofilled from the AI read on the client, else empty), and templated fields (config
        /// value starting with '{') are computed using the set short code and the other field values.
        /// </summary>
        public Dictionary<string, string> BuildVariantProperties(int? variantTypeId, IDictionary<string, string> editableValues, string setShortCode)
        {
            var variant = FindPresetVariant(variantTypeId);

            var result = new Dictionary<string, string>();
            if (variant is null)
            {
                foreach (var kv in editableValues) result[kv.Key] = kv.Value;
                return result;
            }

            var templated = new List<KeyValuePair<string, string>>();
            foreach (var (alias, configValue) in variant.Properties)
            {
                if (IsControlKey(alias)) continue;

                // A variant is always named after the preset variant, never the AI-read name.
                if (alias.Equals("Name", StringComparison.OrdinalIgnoreCase))
                {
                    result[alias] = configValue;
                    continue;
                }

                if (IsTemplatedValue(configValue))
                    templated.Add(new(alias, configValue));
                else
                {
                    TryGetIgnoreCase(editableValues, alias, out var value);
                    result[alias] = value ?? string.Empty;
                }
            }

            // Compute templated fields once the editable values are in place (so {prop:...} can reference them).
            foreach (var (alias, template) in templated)
                result[alias] = ResolveTemplate(template, result, setShortCode);

            return result;
        }

        /// <summary>
        /// Searches existing base cards (no variant type) for an exact display-name match.
        /// Returns the matched base card's id and display name, or (null, null) when nothing matches.
        /// </summary>
        public (int? BaseId, string? MatchedName) FindPotentialBaseCard(int siteId, string cardName)
        {
            if (string.IsNullOrWhiteSpace(cardName)) return (null, null);

            var existing = _cardService.Search(new CardSearchQuery(10, siteId)
            {
                Query = cardName,
                VariantTypeIds = [0]
            }, out _);

            if (existing.Length > 0)
            {
                var found = existing.FirstOrDefault(it => it.DisplayName.Equals(cardName, StringComparison.OrdinalIgnoreCase));
                if (found != null) return (found.BaseId, found.DisplayName);
            }

            return (null, null);
        }

        private static bool TryGetIgnoreCase(IDictionary<string, string> data, string key, out string? value)
        {
            foreach (var kvp in data)
            {
                if (kvp.Key.Equals(key, StringComparison.OrdinalIgnoreCase))
                {
                    value = kvp.Value;
                    return true;
                }
            }
            value = null;
            return false;
        }

        /// <summary>
        /// Computes a 64-bit difference hash (dHash) as a 16-char hex string.
        /// Resize to 9x8 grayscale, compare each pixel to its right neighbour per row.
        /// </summary>
        private static string ComputeDHash(string base64Image)
        {
            var bytes = Convert.FromBase64String(base64Image);
            using var image = SixLabors.ImageSharp.Image.Load<L8>(bytes); // L8 = 8-bit grayscale
            image.Mutate(ctx => ctx.Resize(9, 8));

            ulong hash = 0;
            ulong bit = 1;
            for (int y = 0; y < 8; y++)
            {
                for (int x = 0; x < 8; x++)
                {
                    if (image[x, y].PackedValue > image[x + 1, y].PackedValue)
                        hash |= bit;
                    bit <<= 1;
                }
            }
            return hash.ToString("x16");
        }

        // A raw JsonObject, because the SDK camelCases the keys of Schema.Properties ("Name" -> "name").
        private static JsonObject BuildResponseSchema(IReadOnlyList<CardPropertyConfig> props)
        {
            var properties = new JsonObject();
            foreach (var prop in props)
                properties[prop.Alias] = new JsonObject { ["type"] = "string", ["description"] = prop.Description ?? string.Empty };

            return new JsonObject
            {
                ["type"] = "object",
                ["properties"] = properties,
                ["required"] = new JsonArray(props.Select(p => (JsonNode)JsonValue.Create(p.Alias)).ToArray())
            };
        }

        private static string CropImageToBase64(string base64Image, CropRegionConfig region)
        {
            var imageBytes = Convert.FromBase64String(base64Image);
            using var image = SixLabors.ImageSharp.Image.Load(imageBytes);

            int x = (int)(image.Width  * region.X1 / 100.0);
            int y = (int)(image.Height * region.Y1 / 100.0);
            int w = (int)(image.Width  * (region.X2 - region.X1) / 100.0);
            int h = (int)(image.Height * (region.Y2 - region.Y1) / 100.0);

            var cropped = image.Clone(ctx => ctx.Crop(new Rectangle(x, y, w, h)));
            using var stream = new MemoryStream();
            cropped.SaveAsPng(stream);
            return Convert.ToBase64String(stream.ToArray());
        }

        private GameConfig LoadGameConfig(string promptsRoot)
        {
            var promptsFolder = _settingsService.GetSiteSettings().AIPromptFolder;
            if (string.IsNullOrWhiteSpace(promptsRoot)) throw new Exception("No prompts folder");

            var json = File.ReadAllText(Path.Combine(promptsRoot, promptsFolder, "Config.json"));
            return JsonSerializer.Deserialize<GameConfig>(json, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            }) ?? throw new Exception($"Failed to load config for {promptsFolder}");
        }

        // ── Minimal config models (mirrors WPF CardReader Config.json shape) ──

        private class GameConfig
        {
            public string InitialPrompt { get; set; } = string.Empty;
            public string CardDetectionPrompt { get; set; } = string.Empty;
            public List<CardTypeConfig> Types { get; set; } = [];
            public List<PresetConfig> Presets { get; set; } = [];
            public KeywordDetectionConfig? KeywordDetection { get; set; }
        }

        private class PresetConfig
        {
            public string Name { get; set; } = string.Empty;
            public int Id { get; set; }
            public List<PresetVariantConfig> Variants { get; set; } = [];
        }

        private class PresetVariantConfig
        {
            public int Id { get; set; }
            public Dictionary<string, string> Properties { get; set; } = [];
        }

        private class CardTypeConfig
        {
            public string Type { get; set; } = string.Empty;
            public string PromptFile { get; set; } = string.Empty;
            public bool IsDoubleSided { get; set; }
            public string? BackSidePromptFile { get; set; }
            // Whether the back-side image is resized/padded to the standard size. Some cards have a
            // differently-sized back, so this can be disabled to keep the back at its natural size.
            public bool ResizeBackSide { get; set; } = true;
            public List<CardPropertyConfig> Properties { get; set; } = [];
            public List<CardPropertyConfig> BackSideProperties { get; set; } = [];

            public IEnumerable<CardPropertyConfig> AllProperties => Properties.Concat(BackSideProperties);
        }

        private class CardPropertyConfig
        {
            public string Alias { get; set; } = string.Empty;
            public string? Description { get; set; }
            public bool ToTitleCase { get; set; }
            public string? Split { get; set; }
            // Constant can be a number (e.g. 3) or a string (e.g. "Todo"), so keep it as a raw JSON element.
            public JsonElement? Constant { get; set; }
            public CropRegionConfig? CropRegion { get; set; }
            // Optional value mappings applied to the AI output (case-insensitive exact match on "from").
            public List<MappingConfig>? Mapping { get; set; }
            // When set, the field is read-only and computed on approval from this template.
            public string? Templated { get; set; }
        }

        private class MappingConfig
        {
            public string From { get; set; } = string.Empty;
            public string To { get; set; } = string.Empty;
        }

        private class CropRegionConfig
        {
            public double X1 { get; set; }
            public double Y1 { get; set; }
            public double X2 { get; set; }
            public double Y2 { get; set; }
        }
    }

    public class ImportPreset
    {
        public string Name { get; set; } = string.Empty;
        public int Id { get; set; }
        public List<ImportPresetVariant> Variants { get; set; } = [];
    }

    public class ImportPresetVariant
    {
        /// <summary>Null for the set's base printing (a card variant without a variant type).</summary>
        public int? VariantTypeId { get; set; }
        public string Name { get; set; } = string.Empty;
        public List<ImportPresetField> Fields { get; set; } = [];
    }

    public class ImportPresetField
    {
        public string Alias { get; set; } = string.Empty;
        public bool Templated { get; set; }
    }
}
