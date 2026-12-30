// Puts U+200B between the words of Thai text, line by line. Thai is written without spaces and the game's engine knows no Thai words,
// so a line could not end anywhere. macOS has a dictionary for it. Used by thai.py.
import Foundation
import NaturalLanguage

let words = NLTokenizer(unit: .word)
words.setLanguage(.thai)

func thai(_ c: Character) -> Bool { c.unicodeScalars.first.map { $0.value >= 0x0E00 && $0.value <= 0x0E7F } ?? false }

while let line = readLine(strippingNewline: true) {
    let plain = line.replacingOccurrences(of: "\u{200B}", with: "")
    words.string = plain
    var out = "", last = plain.startIndex
    words.enumerateTokens(in: plain.startIndex..<plain.endIndex) { r, _ in
        out += plain[last..<r.lowerBound]
        if let before = out.last, thai(before), let first = plain[r].first, thai(first), first != "ๆ", first != "ฯ" { out += "\u{200B}" }
        out += plain[r]
        last = r.upperBound
        return true
    }
    out += plain[last...]
    print(out)
}
