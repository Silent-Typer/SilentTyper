import Foundation

enum TypingStep: Equatable {
    case character(Character)
    case backspace
    case pause
    case sentencePause
}

func typingPlan(_ text: String, mistakes: Bool, nextInterval: () -> Int = { Int.random(in: 20...35) }) -> [TypingStep] {
    let chars = Array(text)
    var result: [TypingStep] = []
    var cursor = 0
    var words = 0
    var nextMistake = max(1, nextInterval())
    while cursor < chars.count {
        if chars[cursor].isWhitespace {
            result.append(.character(chars[cursor])); cursor += 1; continue
        }
        let start = cursor
        while cursor < chars.count && !chars[cursor].isWhitespace { cursor += 1 }
        let word = Array(chars[start..<cursor])
        words += 1
        // Plain ASCII letters avoid uncertain deletion behavior for composed Unicode characters.
        let eligible = word.count >= 3 && word.allSatisfy { c in
            c.unicodeScalars.count == 1 && c.unicodeScalars.allSatisfy { (65...90).contains($0.value) || (97...122).contains($0.value) }
        }
        if mistakes && words >= nextMistake && eligible {
            var typo = word
            let position = word.count / 2
            typo[position] = word[position] == "e" ? "r" : "e"
            result += typo.map { .character($0) }
            result.append(.pause)
            result += Array(repeating: .backspace, count: typo.count)
            result.append(.pause)
            result += word.map { .character($0) }
            nextMistake = words + max(1, nextInterval())
        } else {
            result += word.map { .character($0) }
        }
    }
    var withSentences: [TypingStep] = []
    for i in result.indices {
        withSentences.append(result[i])
        guard case .character(let c) = result[i], ".!?".contains(c) else { continue }
        var next = i + 1
        while next < result.count {
            if case .character(let close) = result[next], "\"'”’)]".contains(close) { next += 1 } else { break }
        }
        let endsSentence: Bool
        if next == result.count { endsSentence = true }
        else if case .character(let following) = result[next] { endsSentence = following.isWhitespace }
        else { endsSentence = false }
        if endsSentence {
            // Place the pause after any closing quotes, rather than splitting them off.
            if next == i + 1 { withSentences.append(.sentencePause) }
        }
        if "\"'”’)]".contains(c) { continue }
    }
    // Closing quotes/brackets after terminal punctuation also mark sentence ends.
    for i in withSentences.indices.reversed() {
        guard case .character(let c) = withSentences[i], "\"'”’)]".contains(c) else { continue }
        let boundary = i + 1 == withSentences.count || {
            if case .character(let next) = withSentences[i + 1] { return next.isWhitespace }; return false
        }()
        guard boundary else { continue }
        var previous = i - 1
        while previous >= 0 {
            if case .character(let c) = withSentences[previous], "\"'”’)]".contains(c) { previous -= 1 } else { break }
        }
        if previous >= 0, case .character(let c) = withSentences[previous], ".!?".contains(c) {
            withSentences.insert(.sentencePause, at: i + 1)
        }
    }
    return withSentences
}
