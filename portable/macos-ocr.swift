import Foundation
import Vision

guard CommandLine.arguments.count == 2 else {
    fputs("Expected a local image path.\n", stderr)
    exit(2)
}

let request = VNRecognizeTextRequest()
request.recognitionLevel = .accurate
request.usesLanguageCorrection = true

do {
    let available = try request.supportedRecognitionLanguages()
    let selected = ["nl-NL", "en-US"].filter { available.contains($0) }
    if !selected.isEmpty { request.recognitionLanguages = selected }
    let handler = VNImageRequestHandler(url: URL(fileURLWithPath: CommandLine.arguments[1]), options: [:])
    try handler.perform([request])
    let lines = request.results?.compactMap { $0.topCandidates(1).first?.string } ?? []
    print(lines.joined(separator: "\n"))
} catch {
    fputs("Local macOS OCR: \(error)\n", stderr)
    exit(1)
}
