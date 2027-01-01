import Foundation

enum TestSource: String, CaseIterable, Identifiable, Codable {
    case youtube = "YouTube"
    case spotify = "Spotify"
    case browser = "Browser"
    case controlled = "Controlled audio"
    var id: String { rawValue }
}

struct CaptureStatistics: Codable, Sendable {
    var frames: Int64 = 0
    var receivedBuffers: Int64 = 0
    var nonzeroSamples: Int64 = 0
    var peak: Double = 0
    let sampleRate: Int = 48_000
    let channels: Int = 2
    var seconds: Double { Double(frames) / Double(sampleRate) }
}

struct CaptureRecord: Identifiable, Codable, Sendable {
    let id: UUID
    let selectedTestSource: String
    let startedAt: Date
    let systemVersion: String
    let deviceFamily: String
    var finishedAt: Date?
    var statistics = CaptureStatistics()
    var stopReason = "Recording did not finish."
    var recovered = false
    let captureAPI = "ScreenCaptureKit .audio"
    let microphoneRecorded = false
    let videoSaved = false

    var audioName: String { id.uuidString + ".wav" }
    var detailsName: String { id.uuidString + ".json" }
    var signalDescription: String {
        if statistics.receivedBuffers == 0 && !recovered {
            return "No app-audio buffers received."
        }
        if statistics.nonzeroSamples == 0 {
            return "No nonzero app-audio samples detected."
        }
        return "Signal received. Listen to verify the intended source."
    }
}

enum CaptureFailure: LocalizedError {
    case unsupportedFormat(String)
    case malformedAudio
    case fileCreation
    var errorDescription: String? {
        switch self {
        case .unsupportedFormat(let format): return "Unsupported capture PCM format: \(format)."
        case .malformedAudio: return "The system delivered an incomplete audio buffer."
        case .fileCreation: return "Could not create the local recording file."
        }
    }
}

enum CaptureFiles {
    static var directory: URL {
        get throws {
            let documents = try FileManager.default.url(for: .documentDirectory,
                in: .userDomainMask, appropriateFor: nil, create: true)
            let folder = documents.appendingPathComponent("Captures", isDirectory: true)
            try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true,
                attributes: [.protectionKey: FileProtectionType.completeUntilFirstUserAuthentication])
            return folder
        }
    }

    static func audioURL(for record: CaptureRecord) throws -> URL {
        try directory.appendingPathComponent(record.audioName)
    }

    static func detailsURL(for record: CaptureRecord) throws -> URL {
        try directory.appendingPathComponent(record.detailsName)
    }

    static func pendingURL(for record: CaptureRecord) throws -> URL {
        try directory.appendingPathComponent(record.id.uuidString + ".pending.json")
    }

    static func partialURL(for record: CaptureRecord) throws -> URL {
        try directory.appendingPathComponent(record.id.uuidString + ".wav.recording")
    }

    static func write(_ record: CaptureRecord, pending: Bool) throws {
        let encoder = JSONEncoder()
        encoder.outputFormatting = [.prettyPrinted, .sortedKeys]
        encoder.dateEncodingStrategy = .iso8601
        try encoder.encode(record).write(to: pending ? pendingURL(for: record) : detailsURL(for: record), options: .atomic)
    }

    static func list() throws -> [CaptureRecord] {
        let decoder = JSONDecoder()
        decoder.dateDecodingStrategy = .iso8601
        let files = try FileManager.default.contentsOfDirectory(at: directory,
            includingPropertiesForKeys: nil)
        return files.filter { $0.pathExtension == "json" && !$0.lastPathComponent.hasSuffix(".pending.json") }
            .compactMap { try? decoder.decode(CaptureRecord.self, from: Data(contentsOf: $0)) }
            .filter { record in (try? audioURL(for: record)).map { FileManager.default.fileExists(atPath: $0.path) } ?? false }
            .sorted { $0.startedAt > $1.startedAt }
    }

    /// Recover only our own incomplete files; never replace an existing completed recording.
    /// PCM is examined again because a pending manifest cannot prove the content of the file.
    static func recoverInterrupted() throws -> Int {
        let decoder = JSONDecoder()
        decoder.dateDecodingStrategy = .iso8601
        let files = try FileManager.default.contentsOfDirectory(at: directory, includingPropertiesForKeys: nil)
        var recoveredCount = 0
        for manifest in files where manifest.lastPathComponent.hasSuffix(".pending.json") {
            guard var record = try? decoder.decode(CaptureRecord.self, from: Data(contentsOf: manifest)) else { continue }
            let partial = try partialURL(for: record), final = try audioURL(for: record)
            let finalExists = FileManager.default.fileExists(atPath: final.path)
            let detailsExist = FileManager.default.fileExists(atPath: try detailsURL(for: record).path)
            if finalExists && detailsExist {
                try? FileManager.default.removeItem(at: manifest)
                continue
            }
            guard finalExists || FileManager.default.fileExists(atPath: partial.path) else { continue }
            record.statistics = try PCM16WaveWriter.recover(finalExists ? final : partial, repairHeader: !finalExists)
            record.recovered = true
            record.finishedAt = Date()
            record.stopReason = "Recovered after interruption; timing gaps cannot be reconstructed."
            if !finalExists { try FileManager.default.moveItem(at: partial, to: final) }
            try write(record, pending: false)
            // A retained pending manifest is harmless if interrupted again; the final-file guard
            // prevents any overwrite. It is removed only after the completed metadata exists.
            try? FileManager.default.removeItem(at: manifest)
            recoveredCount += 1
        }
        return recoveredCount
    }
}
