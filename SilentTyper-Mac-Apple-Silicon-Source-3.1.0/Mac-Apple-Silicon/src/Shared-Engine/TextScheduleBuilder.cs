using System.Globalization;

namespace SilentTyper.Core;

public sealed class TextScheduleBuilder
{
    private const double MinimumDelayMilliseconds = 12;
    private static readonly IReadOnlyDictionary<char, KeyPosition> KeyPositions = BuildKeyPositions();

    private static readonly IReadOnlyDictionary<char, string> Neighbours =
        new Dictionary<char, string>
        {
            ['q'] = "wa", ['w'] = "qase", ['e'] = "wsdr", ['r'] = "edft", ['t'] = "rfgy",
            ['y'] = "tghu", ['u'] = "yhji", ['i'] = "ujko", ['o'] = "iklp", ['p'] = "ol",
            ['a'] = "qwsz", ['s'] = "awedxz", ['d'] = "serfcx", ['f'] = "drtgvc",
            ['g'] = "ftyhbv", ['h'] = "gyujnb", ['j'] = "huikmn", ['k'] = "jiolm",
            ['l'] = "kop", ['z'] = "asx", ['x'] = "zsdc", ['c'] = "xdfv",
            ['v'] = "cfgb", ['b'] = "vghn", ['n'] = "bhjm", ['m'] = "njk"
        };

    private static readonly HashSet<string> FluentBigrams = new(StringComparer.Ordinal)
    {
        "th", "he", "in", "er", "an", "re", "on", "at", "en", "nd",
        "ti", "es", "or", "te", "of", "ed", "is", "it", "al", "ar",
        "st", "to", "nt", "ng", "se", "ha", "as", "ou", "io", "le",
        "ve", "co", "me", "de", "hi", "ri", "ro", "ic", "ne", "ea",
        "ra", "ce", "li", "ch", "ll", "be", "ma", "si", "om", "ur"
    };

    public PreparedTypingRun Prepare(string text, TypingOptions options, int? randomSeed = null)
    {
        ArgumentNullException.ThrowIfNull(text);
        options.Validate();

        var normalized = text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        ValidateControlCharacters(normalized);
        var elements = ParseTextElements(normalized);
        if (elements.Count == 0)
        {
            throw new ArgumentException("Text cannot be empty.", nameof(text));
        }

        var pauses = SentencePauses.Select(normalized, elements, randomSeed ?? Random.Shared.Next(), options);
        var extra = TimeSpan.Zero;
        TimeSpan WithPause(TimeSpan due, int index)
        {
            if (pauses.Remove(index)) extra += TimeSpan.FromMilliseconds(options.SentencePauseMs);
            return due + extra;
        }
        var step = options.ExactIntervalMs ?? (12000d / options.WordsPerMinute);
        var targetDuration = TimeSpan.FromMilliseconds(elements.Count * step);
        if (options.ExactIntervalMs.HasValue || options.Mode == TimingMode.Constant)
        {
            // Even spacing needs neither word analysis nor a second pass to scale weights.
            var hold = (int)Math.Round(Math.Min(70d, step / 2));
            var even = new ScheduledInput[elements.Count];
            for (var i = 0; i < even.Length; i++)
            {
                var last = i + 1 == even.Length;
                var action = ToInputAction(elements[i]) with { HoldMilliseconds = last ? 70 : hold };
                even[i] = new ScheduledInput(WithPause(last ? targetDuration : TimeSpan.FromMilliseconds((i + 1) * step), i),
                    action, i + 1, i, false);
            }
            return new PreparedTypingRun(normalized, elements, even, targetDuration + extra, normalized.Contains('\t'), 0, false);
        }

        var random = randomSeed.HasValue ? new Random(randomSeed.Value) : Random.Shared;
        var rhythm = new HumanRhythm(random, options.WpmVariabilityPercent);
        var wordContexts = BuildWordContexts(elements);
        var correctionIndexes = options.Mode == TimingMode.HumanLike
            ? SelectCorrectionIndexes(elements, wordContexts, options.CorrectionPercent, random)
            : new HashSet<int>();
        var correctionDepths = PlanCorrectionDepths(elements, wordContexts, correctionIndexes, random);

        var pending = new List<PendingAction>(elements.Count + (correctionIndexes.Count * 2));
        var completed = 0;

        for (var index = 0; index < elements.Count; index++)
        {
            var element = elements[index];
            if (correctionIndexes.Contains(index))
            {
                var detectionDepth = correctionDepths[index];
                AddCorrectionDetour(
                    pending,
                    elements,
                    wordContexts,
                    index,
                    detectionDepth,
                    ref completed,
                    random,
                    rhythm);
                index += detectionDepth;
                continue;
            }

            completed++;
            var intendedWeight = GetWeight(elements, wordContexts, index, options.Mode, random, rhythm);
            pending.Add(new PendingAction(ToInputAction(element), intendedWeight, completed, index, false));
        }

        var delays = ScaleDelays(pending.Select(item => item.Weight).ToArray(), targetDuration.TotalMilliseconds);
        var holds = PlanKeyHolds(pending, delays, options.Mode, random);
        var schedule = new List<ScheduledInput>(pending.Count);
        var dueMilliseconds = 0d;
        for (var index = 0; index < pending.Count; index++)
        {
            dueMilliseconds += delays[index];
            var item = pending[index];
            schedule.Add(new ScheduledInput(
                WithPause(index == pending.Count - 1 ? targetDuration : TimeSpan.FromMilliseconds(dueMilliseconds), item.SourceElementIndex),
                item.Action with { HoldMilliseconds = holds[index] },
                item.CompletedTextElements,
                item.SourceElementIndex,
                item.IsCorrection));
        }

        return new PreparedTypingRun(
            normalized,
            elements,
            schedule,
            targetDuration + extra,
            normalized.Contains('\t'),
            correctionIndexes.Count,
            options.Mode == TimingMode.HumanLike && options.CorrectionPercent > 0 && correctionIndexes.Count == 0);
    }

    private static readonly string[] AsciiElements = Enumerable.Range(0, 128).Select(i => ((char)i).ToString()).ToArray();

    public static IReadOnlyList<string> ParseTextElements(string normalizedText)
    {
        if (System.Text.Ascii.IsValid(normalizedText) && !normalizedText.Contains('\r'))
        {
            var result = new string[normalizedText.Length];
            for (var i = 0; i < result.Length; i++) result[i] = AsciiElements[normalizedText[i]];
            return result;
        }
        var elements = new List<string>();
        var enumerator = StringInfo.GetTextElementEnumerator(normalizedText);
        while (enumerator.MoveNext())
        {
            elements.Add(enumerator.GetTextElement());
        }

        return elements;
    }

    private static IReadOnlyList<WordContext> BuildWordContexts(IReadOnlyList<string> elements)
    {
        var contexts = new WordContext[elements.Count];
        var cursor = 0;
        while (cursor < elements.Count)
        {
            if (!IsWordCharacter(elements[cursor]))
            {
                cursor++;
                continue;
            }

            var start = cursor;
            while (cursor < elements.Count && IsWordCharacter(elements[cursor]))
            {
                cursor++;
            }

            var length = cursor - start;
            for (var offset = 0; offset < length; offset++)
            {
                contexts[start + offset] = new WordContext(length, offset);
            }
        }

        return contexts;
    }

    private static void ValidateControlCharacters(string text)
    {
        var issues = new List<TextValidationIssue>();
        for (var index = 0; index < text.Length; index++)
        {
            var current = text[index];
            if (char.IsControl(current) && current is not '\n' and not '\t')
            {
                issues.Add(new TextValidationIssue(index, $"U+{(int)current:X4}"));
            }
        }

        if (issues.Count > 0)
        {
            throw new TextValidationException(issues);
        }
    }

    private static HashSet<int> SelectCorrectionIndexes(
        IReadOnlyList<string> elements,
        IReadOnlyList<WordContext> wordContexts,
        int correctionPercent,
        Random random)
    {
        var eligible = elements
            .Select((element, index) => (element, index))
            .Where(item => item.element.Length == 1 && IsQwertyLetter(item.element[0]))
            .Select(item => item.index)
            .ToArray();

        var selected = new HashSet<int>();
        if (correctionPercent == 0 || eligible.Length == 0)
        {
            return selected;
        }

        var targetCount = Math.Clamp(
            (int)Math.Round(eligible.Length * correctionPercent / 100d, MidpointRounding.AwayFromZero),
            0,
            eligible.Length);
        if (targetCount == 0)
        {
            return selected;
        }

        for (var cursor = 0; cursor < eligible.Length; cursor++)
        {
            var swapIndex = random.Next(cursor, eligible.Length);
            (eligible[cursor], eligible[swapIndex]) = (eligible[swapIndex], eligible[cursor]);
        }

        // At ordinary rates, prefer one isolated error per word. This leaves room
        // for delayed recognition and avoids the synthetic look of several errors
        // being corrected inside the same short word.
        var selectedWordStarts = new HashSet<int>();
        bool IsSeparated(int candidate, int distance)
        {
            for (var nearby = candidate - distance + 1; nearby < candidate + distance; nearby++)
            {
                if (selected.Contains(nearby)) return false;
            }
            return true;
        }
        foreach (var candidate in eligible)
        {
            if (selected.Count >= targetCount) break;
            var wordStart = candidate - wordContexts[candidate].Offset;
            if (selectedWordStarts.Contains(wordStart) ||
                !IsSeparated(candidate, 6))
            {
                continue;
            }

            selected.Add(candidate);
            selectedWordStarts.Add(wordStart);
        }

        // Higher requested rates eventually require tighter spacing or multiple
        // errors in a word, but adjacency remains the last resort.
        foreach (var minimumDistance in new[] { 5, 3, 2 })
        {
            foreach (var candidate in eligible)
            {
                if (selected.Count >= targetCount) break;
                if (IsSeparated(candidate, minimumDistance))
                {
                    selected.Add(candidate);
                }
            }
        }

        foreach (var candidate in eligible)
        {
            if (selected.Count >= targetCount) break;
            selected.Add(candidate);
        }

        return selected;
    }

    private static Dictionary<int, int> PlanCorrectionDepths(
        IReadOnlyList<string> elements,
        IReadOnlyList<WordContext> wordContexts,
        IReadOnlySet<int> correctionIndexes,
        Random random)
    {
        var result = new Dictionary<int, int>(correctionIndexes.Count);
        var ordered = correctionIndexes.Order().ToArray();
        for (var position = 0; position < ordered.Length; position++)
        {
            var index = ordered[position];
            var nextCorrection = position + 1 < ordered.Length ? ordered[position + 1] : elements.Count;
            var remainingInWord = Math.Max(0, wordContexts[index].Length - wordContexts[index].Offset - 1);
            var availableBeforeNextCorrection = Math.Max(0, nextCorrection - index - 1);

            // Finishing the word often means the trailing space is entered before
            // the typo becomes visually obvious. Include that space in the detour
            // when it is safe to erase and retype it.
            var fullWordDepth = remainingInWord;
            var firstAfterWord = index + remainingInWord + 1;
            if (firstAfterWord < elements.Count &&
                elements[firstAfterWord] == " " &&
                firstAfterWord < nextCorrection)
            {
                fullWordDepth++;
            }

            var roll = random.NextDouble();
            int desired;
            if (fullWordDepth > 0 &&
                fullWordDepth <= availableBeforeNextCorrection &&
                roll < 0.28d)
            {
                desired = fullWordDepth;
            }
            else
            {
                var localRoll = random.NextDouble();
                desired = localRoll switch
                {
                    < 0.14d => 0,
                    < 0.36d => 1,
                    < 0.64d => 2,
                    < 0.84d => 3,
                    < 0.95d => 4,
                    _ => 5 + random.Next(0, 3)
                };
            }

            result[index] = Math.Min(desired, Math.Min(remainingInWord, availableBeforeNextCorrection));
            if (desired == fullWordDepth && fullWordDepth <= availableBeforeNextCorrection)
            {
                result[index] = fullWordDepth;
            }
        }

        return result;
    }

    private static void AddCorrectionDetour(
        ICollection<PendingAction> pending,
        IReadOnlyList<string> elements,
        IReadOnlyList<WordContext> wordContexts,
        int correctionIndex,
        int detectionDepth,
        ref int completed,
        Random random,
        HumanRhythm rhythm)
    {
        var wrong = GetNeighbour(elements[correctionIndex][0], random);
        var mistakeWeight = GetWeight(
                elements,
                wordContexts,
                correctionIndex,
                TimingMode.HumanLike,
                random,
                rhythm) *
            (0.82d + (random.NextDouble() * 0.16d));
        pending.Add(new PendingAction(
            InputAction.Unicode(wrong.ToString()),
            mistakeWeight,
            completed,
            correctionIndex,
            true));

        // The typist's hands keep moving even though the visible word is already
        // wrong. Progress does not advance until the detour is erased and retyped.
        for (var offset = 1; offset <= detectionDepth; offset++)
        {
            var sourceIndex = correctionIndex + offset;
            var continuationWeight = GetWeight(
                    elements,
                    wordContexts,
                    sourceIndex,
                    TimingMode.HumanLike,
                    random,
                    rhythm) *
                (0.88d + (random.NextDouble() * 0.12d));
            pending.Add(new PendingAction(
                ToInputAction(elements[sourceIndex]),
                continuationWeight,
                completed,
                sourceIndex,
                true));
        }

        for (var eraseOffset = detectionDepth; eraseOffset >= 0; eraseOffset--)
        {
            var isRecognitionBackspace = eraseOffset == detectionDepth;
            var wordEndOffset = wordContexts[correctionIndex].Length - wordContexts[correctionIndex].Offset - 1;
            var reachedWordEnd = detectionDepth >= wordEndOffset;
            double backspaceWeight;
            if (isRecognitionBackspace)
            {
                // Recognition is a visible stop, especially after the typist has
                // already committed the whole word and its following space.
                backspaceWeight = reachedWordEnd
                    ? 3.1d + (random.NextDouble() * (1.8d + (1.2d * rhythm.Amount)))
                    : 2.25d + (random.NextDouble() * (1.25d + (0.9d * rhythm.Amount)));
            }
            else
            {
                // Backspaces are quick but individually visible. A small catch in
                // longer rewinds prevents the deletion from looking like one burst.
                var erasedCount = detectionDepth - eraseOffset;
                backspaceWeight = 0.62d + (random.NextDouble() * 0.34d);
                if (erasedCount > 0 && erasedCount % 4 == 0)
                {
                    backspaceWeight *= 1.25d + (random.NextDouble() * 0.35d);
                }
            }

            pending.Add(new PendingAction(
                InputAction.Backspace,
                backspaceWeight,
                completed,
                correctionIndex + eraseOffset,
                true));
        }

        for (var offset = 0; offset <= detectionDepth; offset++)
        {
            var sourceIndex = correctionIndex + offset;
            completed++;
            var correctedWeight = GetWeight(
                elements,
                wordContexts,
                sourceIndex,
                TimingMode.HumanLike,
                random,
                rhythm);
            correctedWeight *= offset == 0
                ? 1.55d + (random.NextDouble() * (0.55d + (0.35d * rhythm.Amount)))
                : 0.82d + (random.NextDouble() * 0.22d);
            pending.Add(new PendingAction(
                ToInputAction(elements[sourceIndex]),
                correctedWeight,
                completed,
                sourceIndex,
                false));
        }
    }

    private static double GetWeight(
        IReadOnlyList<string> elements,
        IReadOnlyList<WordContext> wordContexts,
        int index,
        TimingMode mode,
        Random random,
        HumanRhythm rhythm)
    {
        if (mode == TimingMode.Constant || rhythm.Amount <= 0d)
        {
            return 1d;
        }

        var element = elements[index];
        var word = wordContexts[index];
        var weight = rhythm.NextWeight(word.IsStart);

        // Scheduled delays happen before their action. Boundary pauses therefore
        // belong to the first action after punctuation or a line break—not to the
        // punctuation key itself.
        if (element != "\n" && TryGetPreviousBoundary(elements, index, out var boundary))
        {
            if (boundary == "\n")
            {
                var paragraphPause = index >= 2 && elements[index - 2] == "\n" ? 2.6d : 0d;
                return weight * (1d + rhythm.Amount * (2.8d + paragraphPause + (random.NextDouble() * 2d)));
            }

            if (boundary is "." or "!" or "?")
            {
                return weight * (1d + rhythm.Amount * (1.2d + (random.NextDouble() * 1.6d)));
            }

            if (boundary is "," or ";" or ":")
            {
                return weight * (1d + rhythm.Amount * (0.4d + (random.NextDouble() * 0.85d)));
            }
        }

        if (element == "\n")
        {
            return weight * (1.05d + (random.NextDouble() * 0.2d * rhythm.Amount));
        }

        if (word.IsStart)
        {
            // People prepare a word before their fingers commit to it. This pause
            // is deliberately stronger than key jitter so it remains visible after
            // the whole schedule is normalized to the selected average WPM.
            var planningStrength = 0.78d + (random.NextDouble() * 0.82d);
            if (word.Length >= 8)
            {
                planningStrength += 0.72d + (Math.Min(word.Length - 8, 10) * 0.07d);
            }

            // A sparse, thought-sized hesitation before a word is more convincing
            // than constantly changing every individual key delay.
            if (random.NextDouble() < 0.1d * rhythm.Amount)
            {
                planningStrength += 1.35d + (random.NextDouble() * 1.8d);
            }

            weight *= 1d + (planningStrength * rhythm.Amount);
        }

        if (word.Length >= 8)
        {
            // Long words slow the full run of letters, with a little more care as
            // the typist gets deeper into the spelling instead of a one-key blip.
            var progress = word.Length <= 1 ? 0d : word.Offset / (double)(word.Length - 1);
            var lengthStrength = 0.44d + (Math.Min(word.Length - 8, 12) * 0.05d);
            weight *= 1d + (rhythm.Amount * lengthStrength * (0.82d + (0.58d * progress)));
        }

        if (index > 0 && IsWordCharacter(element) && IsWordCharacter(elements[index - 1]))
        {
            var current = char.ToLowerInvariant(element[0]);
            var previous = char.ToLowerInvariant(elements[index - 1][0]);
            if (KeyPositions.TryGetValue(previous, out var from) && KeyPositions.TryGetValue(current, out var to))
            {
                // Alternating hands allows overlap; moving the same finger to a
                // different key takes longer. These small motor effects sit under
                // the slower word and phrase rhythm rather than replacing it.
                if (from.Finger == to.Finger && current != previous)
                {
                    var reach = Math.Abs(from.X - to.X) + Math.Abs(from.Y - to.Y);
                    weight *= 1d + ((0.18d + (0.06d * Math.Min(reach, 3d))) * rhythm.Amount);
                }
                else if ((from.Finger < 4) != (to.Finger < 4))
                {
                    weight *= 1d - (0.07d * rhythm.Amount);
                }
            }
            if (current == previous)
            {
                weight *= 1d + (0.14d * rhythm.Amount);
            }
            else if (FluentBigrams.Contains(string.Concat(previous, current)))
            {
                weight *= 1d - (0.1d * rhythm.Amount);
            }
        }

        if (index > 0 && IsWordCharacter(element) && IsWordSeparator(elements[index - 1]))
        {
            weight *= 1d + (0.12d * rhythm.Amount);
        }

        if (word.Length >= 4 && word.Offset is > 0 and < 4)
        {
            weight *= 1d - (0.06d * rhythm.Amount * word.Offset / 3d);
        }

        if (element.Length == 1 && char.IsUpper(element[0]) &&
            (index == 0 || elements[index - 1].Length != 1 || !char.IsUpper(elements[index - 1][0])))
        {
            weight *= 1d + (0.08d * rhythm.Amount);
        }

        return weight;
    }

    private static bool TryGetPreviousBoundary(IReadOnlyList<string> elements, int index, out string boundary)
    {
        boundary = string.Empty;
        if (index <= 0 || IsClosingDelimiter(elements[index]) || IsBoundary(elements[index]))
        {
            return false;
        }

        var cursor = index - 1;
        while (cursor >= 0 && IsClosingDelimiter(elements[cursor]))
        {
            cursor--;
        }

        if (cursor < 0 || !IsBoundary(elements[cursor]))
        {
            return false;
        }

        // A decimal, grouped number, or time is one continuous token, not a
        // sentence or clause boundary (3.14, 1,000, 12:30).
        if (cursor > 0 && elements[cursor] is "." or "," or ":" &&
            IsNumericElement(elements[cursor - 1]) && IsNumericElement(elements[index])) return false;

        boundary = elements[cursor];
        return true;
    }

    private static bool IsClosingDelimiter(string element) => element is "\"" or "'" or ")" or "]" or "}" or "”" or "’" or "»";

    private static bool IsBoundary(string element) => element is "\n" or "." or "!" or "?" or "," or ";" or ":";

    private static bool IsNumericElement(string element) => element.Length == 1 && char.IsDigit(element[0]);

    private static IReadOnlyDictionary<char, KeyPosition> BuildKeyPositions()
    {
        string[] fingers = ["qaz", "wsx", "edc", "rfvtgb", "yhnujm", "ik", "ol", "p"];
        string[] rows = ["qwertyuiop", "asdfghjkl", "zxcvbnm"];
        double[] offsets = [0d, 0.25d, 0.75d];
        var keys = new Dictionary<char, KeyPosition>();
        for (var row = 0; row < rows.Length; row++)
        {
            for (var column = 0; column < rows[row].Length; column++)
            {
                var letter = rows[row][column];
                keys[letter] = new KeyPosition(column + offsets[row], row, Array.FindIndex(fingers, group => group.Contains(letter)));
            }
        }
        return keys;
    }

    private readonly record struct KeyPosition(double X, int Y, int Finger);

    private static bool IsWordCharacter(string element) =>
        element.Length == 1 && char.IsLetter(element[0]);

    private static bool IsWordSeparator(string element) =>
        element is " " or "\t" or "\n" or "-" or "—";

    private static double[] ScaleDelays(double[] weights, double targetMilliseconds)
    {
        if (targetMilliseconds < MinimumDelayMilliseconds * weights.Length)
        {
            throw new InvalidOperationException("The selected speed cannot safely accommodate the prepared correction schedule.");
        }

        var result = new double[weights.Length];
        var active = Enumerable.Range(0, weights.Length).ToHashSet();
        var remainingTarget = targetMilliseconds;

        while (active.Count > 0)
        {
            var remainingWeight = active.Sum(index => weights[index]);
            var clamped = active
                .Where(index => remainingTarget * weights[index] / remainingWeight < MinimumDelayMilliseconds)
                .ToArray();

            if (clamped.Length == 0)
            {
                foreach (var index in active)
                {
                    result[index] = remainingTarget * weights[index] / remainingWeight;
                }

                break;
            }

            foreach (var index in clamped)
            {
                result[index] = MinimumDelayMilliseconds;
                remainingTarget -= MinimumDelayMilliseconds;
                active.Remove(index);
            }
        }

        return result;
    }

    // Real typists hold each key for roughly 60-130 ms, and the hold varies
    // from key to key. A fixed, tiny hold is one of the clearest signs of a
    // machine. The hold is capped so it always ends well before the next key
    // is due, so it never slows the chosen WPM.
    private static int[] PlanKeyHolds(
        IReadOnlyList<PendingAction> pending,
        IReadOnlyList<double> delays,
        TimingMode mode,
        Random random)
    {
        var holds = new int[pending.Count];
        for (var index = 0; index < pending.Count; index++)
        {
            var action = pending[index].Action;
            double hold;
            if (mode == TimingMode.Constant)
            {
                hold = 70d;
            }
            else
            {
                // Bell-shaped spread around ~88 ms.
                var bell = (random.NextDouble() + random.NextDouble() + random.NextDouble()) / 3d;
                hold = 58d + (bell * 62d);
                hold *= action.Kind switch
                {
                    InputActionKind.Backspace when pending[index].IsCorrection => 0.78d,
                    InputActionKind.Enter => 1.12d,
                    InputActionKind.UnicodeText when action.Text == " " => 0.9d,
                    InputActionKind.UnicodeText when action.Text is { Length: 1 } text && char.IsUpper(text[0]) => 1.1d,
                    _ => 1d
                };
            }

            var gapToNext = index + 1 < delays.Count ? delays[index + 1] : 200d;
            var cap = Math.Max(8d, gapToNext * 0.5d);
            holds[index] = (int)Math.Round(Math.Clamp(hold, 8d, cap));
        }

        return holds;
    }

    private static InputAction ToInputAction(string element) => element switch
    {
        "\n" => InputAction.Enter,
        "\t" => InputAction.Tab,
        _ => InputAction.Unicode(element)
    };

    private static bool IsQwertyLetter(char value) => Neighbours.ContainsKey(char.ToLowerInvariant(value));

    private static char GetNeighbour(char intended, Random random)
    {
        var lower = char.ToLowerInvariant(intended);
        var candidates = Neighbours[lower];
        var neighbour = candidates[random.Next(candidates.Length)];
        return char.IsUpper(intended) ? char.ToUpperInvariant(neighbour) : neighbour;
    }

    private sealed record PendingAction(
        InputAction Action,
        double Weight,
        int CompletedTextElements,
        int SourceElementIndex,
        bool IsCorrection);

    private readonly record struct WordContext(int Length, int Offset)
    {
        public bool IsStart => Length > 0 && Offset == 0;
    }

    private sealed class HumanRhythm
    {
        private readonly Random _random;
        private readonly double _amount;
        private double _tempoDrift;
        private double _targetDrift;
        private double _wordTempo = 1d;
        private int _phraseWordsRemaining;

        public HumanRhythm(Random random, int variabilityPercent)
        {
            _random = random;
            var normalized = variabilityPercent / 100d;
            // Human differences need enough contrast to be perceptible. A curved
            // response gives the normal 20-45% range meaningful variation while
            // preserving a true zero and keeping the upper end controllable.
            _amount = normalized <= 0d ? 0d : Math.Pow(normalized, 0.45d);
        }

        public double Amount => _amount;

        public double NextWeight(bool startsWord = false)
        {
            if (_amount <= 0) return 1d;

            // Phrase tempo changes are sustained long enough to be visible. Word
            // tempo adds smaller bursts that remain coherent across every letter.
            if (startsWord)
            {
                if (_phraseWordsRemaining <= 0)
                {
                    _phraseWordsRemaining = _random.Next(2, 7);
                    var phraseKind = _random.NextDouble();
                    _targetDrift = phraseKind switch
                    {
                        < 0.36d => -(0.34d + (_random.NextDouble() * 0.32d)) * _amount,
                        < 0.78d => (0.38d + (_random.NextDouble() * 0.48d)) * _amount,
                        _ => (((_random.NextDouble() + _random.NextDouble()) - 1d) * 0.24d) * _amount
                    };
                    _targetDrift = Math.Clamp(_targetDrift, -0.58d, 0.88d);
                }

                _phraseWordsRemaining--;
                var triangular = (_random.NextDouble() + _random.NextDouble()) - 1d;
                _wordTempo = 1d + (triangular * 0.55d * _amount);
                if (_random.NextDouble() < 0.22d * _amount)
                {
                    _wordTempo *= _random.NextDouble() < 0.28d
                        ? 0.66d + (_random.NextDouble() * 0.14d)
                        : 1.26d + (_random.NextDouble() * 0.5d * _amount);
                }

                _wordTempo = Math.Clamp(_wordTempo, 0.52d, 1.82d);
            }

            _tempoDrift += (_targetDrift - _tempoDrift) * (0.25d + (0.08d * _amount));
            var microJitter = ((_random.NextDouble() + _random.NextDouble()) - 1d) * 0.085d * _amount;
            var weight = ((1d + _tempoDrift) * _wordTempo) + microJitter;

            // Occasional thought-sized hesitations complement the predictable
            // word and punctuation pauses without producing noisy key-by-key jumps.
            if (_random.NextDouble() < 0.012d * _amount)
            {
                weight *= 1.65d + (_random.NextDouble() * (0.85d + (0.7d * _amount)));
            }

            return Math.Max(0.28d, weight);
        }
    }
}
