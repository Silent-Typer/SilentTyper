using SilentTyper.Core;

namespace SilentTyper.App.Services;

public sealed record TypingPreset(string Name, string Description, TypingOptions Options)
{
    public static IReadOnlyList<TypingPreset> All { get; } =
    [
        new("Natural", "A conversational pace with small pauses and occasional corrections.",
            new(60, TimingMode.HumanLike, 2, 45, 450, 60)),
        new("Thoughtful", "More time between ideas, with a slower, considered pace.",
            new(42, TimingMode.HumanLike, 3, 70, 900, 85)),
        new("Fluent", "Confident bursts, gentle variation, and fewer corrections.",
            new(95, TimingMode.HumanLike, 1, 30, 250, 35)),
        new("Constant", "Even spacing between characters, with no added mistakes.",
            new(80, TimingMode.Constant, 0, 0))
    ];

    public static TypingPreset? Find(TypingOptions options) => All.FirstOrDefault(preset =>
        options.ExactIntervalMs is null && preset.Options.Mode == options.Mode &&
        preset.Options.SentencePauseMs == options.SentencePauseMs &&
        (options.SentencePauseMs == 0 || preset.Options.SentencePauseChance == options.SentencePauseChance) &&
        (options.Mode == TimingMode.Constant ||
         (preset.Options.CorrectionPercent == options.CorrectionPercent &&
          preset.Options.WpmVariabilityPercent == options.WpmVariabilityPercent)));
}
