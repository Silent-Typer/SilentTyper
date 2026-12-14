using System.Globalization;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SilentTyper.Core;

namespace SilentTyper.Core.Tests;

[TestClass]
public sealed class TextScheduleBuilderTests
{
    private readonly TextScheduleBuilder _builder = new();

    [TestMethod]
    [DataRow(12)]
    [DataRow(250)]
    [DataRow(500)]
    [DataRow(1000)]
    [DataRow(60000)]
    public void FixedIntervalsCountGraphemesAndAddOnlyExplicitPauses(int ms)
    {
        var options = new TypingOptions(60, TimingMode.HumanLike, 100, 100, 333, 100, ms);
        var run = _builder.Prepare("Hello. Next \U0001F44B\U0001F3FD", options, 42);
        Assert.AreEqual(13, run.Schedule.Count);
        for (var i = 0; i < run.Schedule.Count; i++)
            Assert.AreEqual(TimeSpan.FromMilliseconds((i + 1) * ms + (i >= 7 ? 333 : 0)), run.Schedule[i].DueAt);
        Assert.AreEqual(run.Schedule[^1].DueAt, run.TargetDuration);
    }

    [TestMethod]
    public void PausesIncludeOnlyRealBoundariesAndPreserveTheRhythm()
    {
        const string text = "Dr. Patel paid 3.14. “Really?!”\r\nYes… Done.  ";
        foreach (var mode in new[] {TimingMode.Constant, TimingMode.HumanLike})
        {
            var options = new TypingOptions(95, mode, 80, 45, 750, 100);
            var run = _builder.Prepare(text, options, 19);
            var baseline = _builder.Prepare(text, options with { SentencePauseChance = 0 }, 19);
            Assert.AreEqual(baseline.TargetDuration + TimeSpan.FromMilliseconds(2250), run.TargetDuration);
            Assert.AreEqual(run.TargetDuration, run.Schedule[^1].DueAt);
            var starts = new[] { "“", "Yes", "Done" }.Select(s => run.NormalizedText.IndexOf(s, StringComparison.Ordinal)).ToArray();
            for (int i = 0; i < run.Schedule.Count; i++)
            {
                var original = baseline.Schedule[i];
                var added = TimeSpan.FromMilliseconds(750 * starts.Count(index => index <= original.SourceElementIndex));
                Assert.AreEqual(original with { DueAt = original.DueAt + added }, run.Schedule[i]);
            }
        }
    }

    [TestMethod]
    public void DraftSeedReplaysTheSamePartialPausesAndCorrections()
    {
        var text = string.Concat(Enumerable.Repeat("Hello 👋. Here we go! 你好。世界！", 20));
        var options = new TypingOptions(70, TimingMode.HumanLike, 10, 50, 500, 60);
        var run = _builder.Prepare(text, options, 385);
        var replay = _builder.Prepare(text, options, 385);
        CollectionAssert.AreEqual(run.Schedule.ToArray(), replay.Schedule.ToArray());
        var count = SentencePauses.Boundaries(text, 385).Count(b => b.Roll < 60);
        Assert.IsTrue(count > 0 && count < 79);
        Assert.AreEqual(TimeSpan.FromSeconds(run.TextElements.Count * 12d / 70) + TimeSpan.FromMilliseconds(count * 500), run.TargetDuration);
    }

    [TestMethod]
    public void ZeroVariationIsEvenAcrossPunctuationAndParagraphs()
    {
        const string text = "One, two. A price of 3.14!\n\nNext paragraph?";
        var human = _builder.Prepare(text, new TypingOptions(60, TimingMode.HumanLike, 0, 0), 71);
        var constant = _builder.Prepare(text, new TypingOptions(60, TimingMode.Constant, 0), 71);

        CollectionAssert.AreEqual(GetDelays(constant.Schedule.ToArray()).ToArray(), GetDelays(human.Schedule.ToArray()).ToArray());
        Assert.AreEqual(text, Replay(human.Schedule));
    }

    [TestMethod]
    public void NumbersAreTypedAsContinuousTokens()
    {
        const string text = "123.456 123,456 12:30 123. 456";
        var run = _builder.Prepare(text, new TypingOptions(60, TimingMode.HumanLike, 0, 80), 19);
        var decimalDelay = DelayForSourceIndex(run.Schedule, text.IndexOf('.') + 1);
        var groupedNumberDelay = DelayForSourceIndex(run.Schedule, text.IndexOf(',') + 1);
        var timeDelay = DelayForSourceIndex(run.Schedule, text.IndexOf(':') + 1);
        var sentenceDelay = DelayForSourceIndex(run.Schedule, text.LastIndexOf('.') + 1);

        Assert.IsTrue(sentenceDelay > decimalDelay * 1.5d);
        Assert.IsTrue(sentenceDelay > groupedNumberDelay * 1.5d);
        Assert.IsTrue(sentenceDelay > timeDelay * 1.5d);
        Assert.AreEqual(text, Replay(run.Schedule));
    }

    [TestMethod]
    public void ParagraphBreakGetsMoreBreathingRoomThanSingleLineBreak()
    {
        const string text = "abc\nxyz\n\nxyz";
        var lineDelays = new List<double>();
        var paragraphDelays = new List<double>();
        for (var seed = 0; seed < 30; seed++)
        {
            var run = _builder.Prepare(text, new TypingOptions(60, TimingMode.HumanLike, 0, 75), seed);
            lineDelays.Add(DelayForSourceIndex(run.Schedule, 4));
            paragraphDelays.Add(DelayForSourceIndex(run.Schedule, 9));
            Assert.AreEqual(text, Replay(run.Schedule));
            Assert.AreEqual(run.TargetDuration.TotalMilliseconds, run.Schedule[^1].DueAt.TotalMilliseconds, 0.01);
        }
        Assert.IsTrue(paragraphDelays.Average() > lineDelays.Average() * 1.35d);
    }

    [TestMethod]
    public void LargeDraftAtHighCorrectionRateStillPreservesExactText()
    {
        var text = string.Concat(Enumerable.Repeat("a considerable paragraph of complicated terminology. ", 400));
        var run = _builder.Prepare(text, new TypingOptions(100, TimingMode.HumanLike, 50, 60), 31);

        Assert.AreEqual(text, Replay(run.Schedule));
        Assert.AreEqual(run.TargetDuration.TotalMilliseconds, run.Schedule[^1].DueAt.TotalMilliseconds, 0.01);
        Assert.AreEqual((int)Math.Round(text.Count(char.IsLetter) * 0.5d, MidpointRounding.AwayFromZero), run.CorrectionCount);
    }

    [TestMethod]
    [DataRow(10)]
    [DataRow(100)]
    [DataRow(250)]
    public void ConstantScheduleUsesConventionalFiveCharacterWord(int wpm)
    {
        var run = _builder.Prepare(new string('a', 500), new TypingOptions(wpm, TimingMode.Constant, 0), 1);

        var expected = TimeSpan.FromSeconds(500d * 12d / wpm);
        Assert.AreEqual(expected.TotalMilliseconds, run.TargetDuration.TotalMilliseconds, 0.01);
        Assert.AreEqual(expected.TotalMilliseconds, run.Schedule[^1].DueAt.TotalMilliseconds, 0.01);
        Assert.AreEqual(500, run.Schedule[^1].CompletedTextElements);
        Assert.AreEqual(new string('a', 500), Replay(run.Schedule));
        Assert.AreEqual(500, run.Schedule.Count); // every letter is its own keystroke (no merged doubles)
        Assert.IsTrue(run.Schedule.All(item => item.Action.Text is not { Length: > 2 }));
    }

    [TestMethod]
    public void HumanLikeScheduleReconstructsExactTextAfterCorrections()
    {
        const string text = "The quick brown fox jumps over the lazy dog. This is a longer passage with punctuation!";
        var run = _builder.Prepare(text, new TypingOptions(100, TimingMode.HumanLike, 25), 42);

        Assert.IsTrue(run.CorrectionCount > 0);
        Assert.AreEqual(text, Replay(run.Schedule));
        Assert.AreEqual(run.TargetDuration.TotalMilliseconds, run.Schedule[^1].DueAt.TotalMilliseconds, 0.01);
    }

    [TestMethod]
    public void ScheduleIsDeterministicWithFixedSeed()
    {
        var options = new TypingOptions(100, TimingMode.HumanLike, 10);
        var first = _builder.Prepare(new string('a', 500), options, 99);
        var second = _builder.Prepare(new string('a', 500), options, 99);

        CollectionAssert.AreEqual(first.Schedule.ToArray(), second.Schedule.ToArray());
    }

    [TestMethod]
    public void CorrectionPercentageSelectsExactRoundedCount()
    {
        const int letterCount = 1_000;
        var text = new string('a', letterCount);

        var off = _builder.Prepare(text, new TypingOptions(100, TimingMode.HumanLike, 0), 123);
        var custom = _builder.Prepare(text, new TypingOptions(100, TimingMode.HumanLike, 37), 123);
        var maximum = _builder.Prepare(text, new TypingOptions(100, TimingMode.HumanLike, 100), 123);

        Assert.AreEqual(0, off.CorrectionCount);
        Assert.AreEqual(370, custom.CorrectionCount);
        Assert.AreEqual(1_000, maximum.CorrectionCount);
    }

    [TestMethod]
    public void LowCorrectionPercentageCanRoundToZeroForShortText()
    {
        var belowHalf = _builder.Prepare("abcdefghij", new TypingOptions(100, TimingMode.HumanLike, 4), 123);
        var atHalf = _builder.Prepare("abcdefghij", new TypingOptions(100, TimingMode.HumanLike, 5), 123);

        Assert.AreEqual(0, belowHalf.CorrectionCount);
        Assert.AreEqual(1, atHalf.CorrectionCount);
    }

    [TestMethod]
    public void MaximumCorrectionPercentageWorksAtMaximumSpeed()
    {
        var text = new string('a', 1_000);
        var run = _builder.Prepare(text, new TypingOptions(250, TimingMode.HumanLike, 100, 100), 456);

        Assert.AreEqual(text, Replay(run.Schedule));
        Assert.AreEqual(run.TargetDuration.TotalMilliseconds, run.Schedule[^1].DueAt.TotalMilliseconds, 0.01);
    }

    [TestMethod]
    public void UnicodeGraphemesAndLineEndingsArePreserved()
    {
        var source = "Cafe\u0301 🙂\r\nNext\tfield";
        var run = _builder.Prepare(source, new TypingOptions(100, TimingMode.Constant, 0), 1);

        Assert.AreEqual("Cafe\u0301 🙂\nNext\tfield", run.NormalizedText);
        Assert.AreEqual(new StringInfo(run.NormalizedText).LengthInTextElements, run.TextElements.Count);
        Assert.IsTrue(run.HasTabs);
        Assert.AreEqual(run.NormalizedText, Replay(run.Schedule));
    }

    [TestMethod]
    public void UnsupportedControlsReportTheirPositions()
    {
        var exception = Assert.ThrowsExactly<TextValidationException>(() =>
            _builder.Prepare("valid\0bad", new TypingOptions(100, TimingMode.Constant, 0)));

        Assert.AreEqual(5, exception.Issues[0].Utf16Index);
    }

    [TestMethod]
    public void HumanLikeTimingVariesAndPunctuationGetsMoreWeight()
    {
        var run = _builder.Prepare(
            "aaaaaaaaaa. aaaaaaaaaa, aaaaaaaaaa\naaaaaaaaaa",
            new TypingOptions(100, TimingMode.HumanLike, 2),
            7);
        var delays = GetDelays(run.Schedule.Where(item => !item.IsCorrection).ToArray());

        Assert.IsTrue(delays.DistinctBy(value => Math.Round(value, 2)).Count() > 5);
        Assert.AreEqual(run.TargetDuration.TotalMilliseconds, run.Schedule[^1].DueAt.TotalMilliseconds, 0.01);
    }

    [TestMethod]
    public void WpmVariabilityControlsTheStrengthOfHumanRhythm()
    {
        var text = string.Concat(Enumerable.Repeat("ab cd ef gh ij ", 80));
        var steady = _builder.Prepare(text, new TypingOptions(100, TimingMode.HumanLike, 0, 0), 17);
        var maximum = _builder.Prepare(text, new TypingOptions(100, TimingMode.HumanLike, 0, 100), 17);
        var steadyDelays = GetDelays(steady.Schedule.ToArray());
        var maximumDelays = GetDelays(maximum.Schedule.ToArray());

        Assert.IsTrue(StandardDeviation(steadyDelays) < 0.01);
        Assert.IsTrue(StandardDeviation(maximumDelays) > 10);
        Assert.AreEqual(steady.TargetDuration.TotalMilliseconds, steady.Schedule[^1].DueAt.TotalMilliseconds, 0.01);
        Assert.AreEqual(maximum.TargetDuration.TotalMilliseconds, maximum.Schedule[^1].DueAt.TotalMilliseconds, 0.01);
    }

    [TestMethod]
    public void PaceVariationScalesCadenceContinuously()
    {
        var text = string.Concat(Enumerable.Repeat("ab cd ef gh ij kl mn op qr st uv wx yz ", 60));
        var steady = _builder.Prepare(text, new TypingOptions(100, TimingMode.HumanLike, 0, 0), 314);
        var natural = _builder.Prepare(text, new TypingOptions(100, TimingMode.HumanLike, 0, 35), 314);
        var expressive = _builder.Prepare(text, new TypingOptions(100, TimingMode.HumanLike, 0, 100), 314);

        var steadyDeviation = StandardDeviation(GetDelays(steady.Schedule.ToArray()));
        var naturalDeviation = StandardDeviation(GetDelays(natural.Schedule.ToArray()));
        var expressiveDeviation = StandardDeviation(GetDelays(expressive.Schedule.ToArray()));

        Assert.IsTrue(steadyDeviation < naturalDeviation);
        Assert.IsTrue(naturalDeviation < expressiveDeviation);
        Assert.AreEqual(steady.TargetDuration, natural.TargetDuration);
        Assert.AreEqual(natural.TargetDuration, expressive.TargetDuration);
    }

    [TestMethod]
    public void ContextPausesOccurAfterBoundariesRatherThanBeforeThem()
    {
        const string text = "type. next, clause\nagain";
        var run = _builder.Prepare(text, new TypingOptions(100, TimingMode.HumanLike, 0, 60), 91);

        var periodIndex = text.IndexOf('.', StringComparison.Ordinal);
        var commaIndex = text.IndexOf(',', StringComparison.Ordinal);
        var newlineIndex = text.IndexOf('\n');
        var periodDelay = DelayForSourceIndex(run.Schedule, periodIndex);
        var afterPeriodDelay = DelayForSourceIndex(run.Schedule, periodIndex + 1);
        var commaDelay = DelayForSourceIndex(run.Schedule, commaIndex);
        var afterCommaDelay = DelayForSourceIndex(run.Schedule, commaIndex + 1);
        var newlineDelay = DelayForSourceIndex(run.Schedule, newlineIndex);
        var afterNewlineDelay = DelayForSourceIndex(run.Schedule, newlineIndex + 1);

        Assert.IsTrue(afterPeriodDelay > periodDelay * 1.5d);
        Assert.IsTrue(afterCommaDelay > commaDelay * 1.15d);
        Assert.IsTrue(afterNewlineDelay > newlineDelay * 2d);
    }

    [TestMethod]
    public void CorrectionsAvoidAdjacentPositionsWhenTheRateAllowsIt()
    {
        var run = _builder.Prepare(new string('a', 100), new TypingOptions(100, TimingMode.HumanLike, 25, 35), 512);
        var correctedIndexes = run.Schedule
            .Where(item => item.IsCorrection &&
                           item.Action.Kind == InputActionKind.UnicodeText &&
                           !string.Equals(item.Action.Text, run.TextElements[item.SourceElementIndex], StringComparison.Ordinal))
            .Select(item => item.SourceElementIndex)
            .Order()
            .ToArray();

        Assert.AreEqual(25, correctedIndexes.Length);
        Assert.IsFalse(correctedIndexes.Zip(correctedIndexes.Skip(1), (left, right) => right - left).Any(distance => distance == 1));
    }

    [TestMethod]
    public void SomeMistakesContinueIntoTheWordBeforeBeingCorrected()
    {
        var text = string.Concat(Enumerable.Repeat(
            "People occasionally continue typing complicated terminology before noticing an error. ",
            20));
        var run = _builder.Prepare(text, new TypingOptions(100, TimingMode.HumanLike, 8, 65), 90210);
        var schedule = run.Schedule.ToArray();

        var hasDelayedRecognition = false;
        for (var index = 0; index < schedule.Length - 1; index++)
        {
            var action = schedule[index];
            if (!action.IsCorrection ||
                action.Action.Kind != InputActionKind.UnicodeText ||
                string.Equals(action.Action.Text, run.TextElements[action.SourceElementIndex], StringComparison.Ordinal))
            {
                continue;
            }

            hasDelayedRecognition = schedule[index + 1].IsCorrection &&
                                    schedule[index + 1].Action.Kind == InputActionKind.UnicodeText;
            if (hasDelayedRecognition) break;
        }

        Assert.IsTrue(hasDelayedRecognition, "Expected at least one error to carry into the word before backspacing.");
        Assert.AreEqual(text, Replay(run.Schedule));
    }

    [TestMethod]
    public void SomeMistakesReachTheEndOfTheWordBeforeRecognition()
    {
        var text = string.Concat(Enumerable.Repeat(
            "characteristically unpredictable experimentation occasionally happens ",
            40));
        var run = _builder.Prepare(text, new TypingOptions(100, TimingMode.HumanLike, 3, 35), 4417);
        var schedule = run.Schedule.ToArray();
        var reachedEndOfWord = false;

        for (var scheduleIndex = 0; scheduleIndex < schedule.Length; scheduleIndex++)
        {
            var mistake = schedule[scheduleIndex];
            if (!mistake.IsCorrection ||
                mistake.Action.Kind != InputActionKind.UnicodeText ||
                string.Equals(mistake.Action.Text, run.TextElements[mistake.SourceElementIndex], StringComparison.Ordinal))
            {
                continue;
            }

            var sourceWordEnd = mistake.SourceElementIndex;
            while (sourceWordEnd + 1 < run.TextElements.Count &&
                   run.TextElements[sourceWordEnd + 1].Length == 1 &&
                   char.IsLetter(run.TextElements[sourceWordEnd + 1][0]))
            {
                sourceWordEnd++;
            }

            var firstBackspace = Array.FindIndex(
                schedule,
                scheduleIndex + 1,
                item => item.IsCorrection && item.Action.Kind == InputActionKind.Backspace);
            if (firstBackspace < 0) continue;

            reachedEndOfWord = schedule
                .Skip(scheduleIndex + 1)
                .Take(firstBackspace - scheduleIndex - 1)
                .Any(item => item.SourceElementIndex >= sourceWordEnd);
            if (reachedEndOfWord) break;
        }

        Assert.IsTrue(reachedEndOfWord, "Expected at least one correction after the rest of the word was typed.");
        Assert.AreEqual(text, Replay(run.Schedule));
    }

    [TestMethod]
    public void MultiCharacterRewindsUseVisibleBackspaceCadence()
    {
        var text = string.Concat(Enumerable.Repeat(
            "Realistic corrections should rewind at a readable human pace. ",
            35));
        var run = _builder.Prepare(text, new TypingOptions(100, TimingMode.HumanLike, 5, 35), 1977);
        var schedule = run.Schedule.ToArray();
        var delays = GetDelays(schedule);
        var continuedBackspaceDelays = Enumerable.Range(1, schedule.Length - 1)
            .Where(index => schedule[index].Action.Kind == InputActionKind.Backspace &&
                            schedule[index - 1].Action.Kind == InputActionKind.Backspace)
            .Select(index => delays[index])
            .ToArray();

        Assert.IsTrue(continuedBackspaceDelays.Length > 10);
        Assert.IsTrue(continuedBackspaceDelays.Average() > 30d,
            $"Expected visible backspaces, observed {continuedBackspaceDelays.Average():F1} ms on average.");
    }

    [TestMethod]
    public void DefaultVariationProducesClearlyDifferentWordTempos()
    {
        var text = string.Concat(Enumerable.Repeat(
            "rapid motion changes across simple phrases create natural cadence ",
            60));
        var run = _builder.Prepare(text, new TypingOptions(100, TimingMode.HumanLike, 0, 35), 613);
        var schedule = run.Schedule.ToArray();
        var delays = GetDelays(schedule);
        var wordAverages = new List<double>();
        var currentWord = new List<double>();

        for (var index = 0; index < schedule.Length; index++)
        {
            var sourceIndex = schedule[index].SourceElementIndex;
            var isLetter = sourceIndex >= 0 && sourceIndex < text.Length && char.IsLetter(text[sourceIndex]);
            if (isLetter)
            {
                currentWord.Add(delays[index]);
            }
            else if (currentWord.Count > 0)
            {
                wordAverages.Add(currentWord.Average());
                currentWord.Clear();
            }
        }

        var ordered = wordAverages.Order().ToArray();
        var tenthPercentile = ordered[(int)(ordered.Length * 0.1d)];
        var ninetiethPercentile = ordered[(int)(ordered.Length * 0.9d)];
        Assert.IsTrue(ninetiethPercentile / tenthPercentile > 2.25d,
            $"Expected distinct word tempos, observed a {ninetiethPercentile / tenthPercentile:F2}x spread.");
    }

    [TestMethod]
    public void MaximumVariationCannotCollapseIntoNearConstantTiming()
    {
        var text = string.Concat(Enumerable.Repeat(
            "maximum variation alternates deliberate phrases with rapid typing bursts ",
            70));
        var run = _builder.Prepare(text, new TypingOptions(90, TimingMode.HumanLike, 0, 100), 991);
        var delays = GetDelays(run.Schedule.ToArray()).Order().ToArray();
        var tenthPercentile = delays[(int)(delays.Length * 0.1d)];
        var ninetiethPercentile = delays[(int)(delays.Length * 0.9d)];

        Assert.IsTrue(ninetiethPercentile / tenthPercentile > 3.25d,
            $"Expected maximum variation to be unmistakable, observed only a {ninetiethPercentile / tenthPercentile:F2}x spread.");
    }

    [TestMethod]
    public void PaceVariationCreatesWordPlanningPausesAndLongWordSlowdown()
    {
        var text = string.Concat(Enumerable.Repeat("cat extraordinarily dog mischaracterization ", 80));
        var run = _builder.Prepare(text, new TypingOptions(100, TimingMode.HumanLike, 0, 100), 808);
        var delays = GetDelays(run.Schedule.ToArray());
        var firstLetterDelays = new List<double>();
        var shortWordInteriorDelays = new List<double>();
        var longWordInteriorDelays = new List<double>();

        for (var scheduleIndex = 0; scheduleIndex < run.Schedule.Count; scheduleIndex++)
        {
            var sourceIndex = run.Schedule[scheduleIndex].SourceElementIndex;
            if (!char.IsLetter(text[sourceIndex])) continue;

            var wordStart = sourceIndex == 0 || !char.IsLetter(text[sourceIndex - 1]);
            if (wordStart)
            {
                firstLetterDelays.Add(delays[scheduleIndex]);
                continue;
            }

            var start = sourceIndex;
            while (start > 0 && char.IsLetter(text[start - 1])) start--;
            var end = sourceIndex;
            while (end + 1 < text.Length && char.IsLetter(text[end + 1])) end++;
            var wordLength = end - start + 1;
            (wordLength >= 8 ? longWordInteriorDelays : shortWordInteriorDelays).Add(delays[scheduleIndex]);
        }

        Assert.IsTrue(firstLetterDelays.Average() > shortWordInteriorDelays.Average() * 1.2d);
        Assert.IsTrue(longWordInteriorDelays.Average() > shortWordInteriorDelays.Average() * 1.12d);
    }

    [TestMethod]
    public void WpmVariabilityMustBeBetweenZeroAndOneHundredPercent()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            _builder.Prepare("text", new TypingOptions(100, TimingMode.HumanLike, 0, 101)));
    }

    [TestMethod]
    public void RemainderBeginsAtCompletedTextElement()
    {
        var run = _builder.Prepare("one🙂two", new TypingOptions(100, TimingMode.Constant, 0));

        Assert.AreEqual("🙂two", run.GetUnsentRemainder(3));
    }

    private static IReadOnlyList<double> GetDelays(IReadOnlyList<ScheduledInput> schedule)
    {
        var values = new double[schedule.Count];
        var previous = TimeSpan.Zero;
        for (var index = 0; index < schedule.Count; index++)
        {
            values[index] = (schedule[index].DueAt - previous).TotalMilliseconds;
            previous = schedule[index].DueAt;
        }

        return values;
    }

    private static double StandardDeviation(IReadOnlyList<double> values)
    {
        var average = values.Average();
        return Math.Sqrt(values.Average(value => Math.Pow(value - average, 2)));
    }

    private static double DelayForSourceIndex(IReadOnlyList<ScheduledInput> schedule, int sourceIndex)
    {
        var scheduleIndex = schedule.ToList().FindIndex(item => !item.IsCorrection && item.SourceElementIndex == sourceIndex);
        Assert.IsTrue(scheduleIndex >= 0, $"No scheduled action was found for source index {sourceIndex}.");
        var previous = scheduleIndex == 0 ? TimeSpan.Zero : schedule[scheduleIndex - 1].DueAt;
        return (schedule[scheduleIndex].DueAt - previous).TotalMilliseconds;
    }

    [TestMethod]
    [DataRow(40)]
    [DataRow(250)]
    public void KeyHoldsAreHumanSizedVariedAndNeverOverlapTheNextKey(int wpm)
    {
        var text = "Hello there, this is a fairly ordinary sentence. Another one follows it!";
        var run = _builder.Prepare(text, new TypingOptions(wpm, TimingMode.HumanLike, 3, 45), 7);

        for (var index = 0; index < run.Schedule.Count; index++)
        {
            var hold = run.Schedule[index].Action.HoldMilliseconds;
            Assert.IsTrue(hold >= 8, $"Hold {hold} ms is too short at {index}.");
            if (index + 1 < run.Schedule.Count)
            {
                var gap = (run.Schedule[index + 1].DueAt - run.Schedule[index].DueAt).TotalMilliseconds;
                Assert.IsTrue(hold <= Math.Max(8, gap * 0.5) + 1, $"Hold {hold} ms overlaps a {gap:0} ms gap at {index}.");
            }
        }

        if (wpm == 40)
        {
            var holds = run.Schedule.Select(item => item.Action.HoldMilliseconds).ToArray();
            Assert.IsTrue(holds.Distinct().Count() > 10, "Holds should vary from key to key.");
            Assert.IsTrue(holds.Average() is > 60 and < 120, $"Average hold {holds.Average():0} ms is not human-sized.");
        }
    }

    [TestMethod]
    public void MixedDraftsPreserveContentAndDeadlinesAcrossTimingModes()
    {
        string[] tokens = ["Test. ", "Hello! ", "42.50", "Next? ", "\t", "\r\n", "👋🏽", "e\u0301", "世界。", " "];
        var random = new Random(314);
        for (var seed = 0; seed < 500; seed++)
        {
            var draft = string.Concat(Enumerable.Range(0, random.Next(1, 80))
                .Select(_ => tokens[random.Next(tokens.Length)]));
            var options = new TypingOptions(random.Next(10, 251),
                seed % 3 == 0 ? TimingMode.Constant : TimingMode.HumanLike,
                random.Next(101), random.Next(101), random.Next(3001), random.Next(101),
                seed % 3 == 2 ? random.Next(12, 60001) : null);
            var run = _builder.Prepare(draft, options, seed);
            Assert.AreEqual(draft.Replace("\r\n", "\n"), Replay(run.Schedule), $"seed {seed}");
            Assert.AreEqual(run.Schedule[^1].DueAt, run.TargetDuration, $"seed {seed}");
            for (var i = 1; i < run.Schedule.Count; i++)
                Assert.IsTrue(run.Schedule[i].DueAt >= run.Schedule[i - 1].DueAt, $"seed {seed}");
        }
    }

    private static string Replay(IEnumerable<ScheduledInput> schedule)
    {
        var value = new List<string>();
        foreach (var item in schedule)
        {
            switch (item.Action.Kind)
            {
                case InputActionKind.UnicodeText:
                    value.AddRange(TextScheduleBuilder.ParseTextElements(item.Action.Text ?? string.Empty));
                    break;
                case InputActionKind.Enter:
                    value.Add("\n");
                    break;
                case InputActionKind.Tab:
                    value.Add("\t");
                    break;
                case InputActionKind.Backspace:
                    if (value.Count > 0) value.RemoveAt(value.Count - 1);
                    break;
            }
        }

        return string.Concat(value);
    }
}
