import Foundation
import CoreMedia
import AudioToolbox

/// A streaming, bounded app-audio sink. All methods belong to CaptureSink's serial queue.
final class PCM16WaveWriter {
    private var record: CaptureRecord
    private var handle: FileHandle?
    private var closed = false
    private(set) var statistics = CaptureStatistics()
    static let maximumFrames: Int64 = 30 * 48_000

    init(record: CaptureRecord) throws {
        self.record = record
        let partial = try CaptureFiles.partialURL(for: record)
        guard FileManager.default.createFile(atPath: partial.path, contents: nil,
            attributes: [.protectionKey: FileProtectionType.completeUntilFirstUserAuthentication]) else {
            throw CaptureFailure.fileCreation
        }
        handle = try FileHandle(forWritingTo: partial)
        try handle?.write(contentsOf: Self.header(frames: 0))
        try CaptureFiles.write(record, pending: true)
    }

    deinit { try? handle?.close() }

    /// Returns true when the exact 30-second frame limit has been reached.
    func append(_ sample: CMSampleBuffer) throws -> Bool {
        guard !closed, let handle else { return true }
        guard sample.isValid, CMSampleBufferDataIsReady(sample),
              let description = CMSampleBufferGetFormatDescription(sample),
              let basic = CMAudioFormatDescriptionGetStreamBasicDescription(description) else {
            throw CaptureFailure.malformedAudio
        }
        let format = basic.pointee
        let isFloat = format.mFormatFlags & kAudioFormatFlagIsFloat != 0
        let isSigned = format.mFormatFlags & kAudioFormatFlagIsSignedInteger != 0
        let planar = format.mFormatFlags & kAudioFormatFlagIsNonInterleaved != 0
        let bigEndian = format.mFormatFlags & kAudioFormatFlagIsBigEndian != 0
        guard format.mFormatID == kAudioFormatLinearPCM,
              abs(format.mSampleRate - 48_000) < 0.001,
              format.mChannelsPerFrame == 2, !bigEndian,
              (isFloat && format.mBitsPerChannel == 32) || (isSigned && format.mBitsPerChannel == 16) else {
            throw CaptureFailure.unsupportedFormat("\(format.mSampleRate) Hz, \(format.mChannelsPerFrame) channel(s), \(format.mBitsPerChannel) bit, flags \(format.mFormatFlags)")
        }
        let sourceFrames = CMSampleBufferGetNumSamples(sample)
        guard sourceFrames >= 0 else { throw CaptureFailure.malformedAudio }
        let frames = min(sourceFrames, Int(Self.maximumFrames - statistics.frames))
        guard frames > 0 else { return statistics.frames >= Self.maximumFrames }
        let bytesPerSample = Int(format.mBitsPerChannel / 8)
        guard format.mBytesPerFrame == UInt32((planar ? 1 : 2) * bytesPerSample),
              format.mFramesPerPacket == 1 else {
            throw CaptureFailure.unsupportedFormat("Padded or packetized PCM")
        }
        var output = Data(capacity: frames * 4)
        var nonzeroSamples: Int64 = 0
        var peak: Double = 0
        try sample.withAudioBufferList { buffers, retainedBlock in
            // The block remains alive through the entire conversion; no source pointer escapes.
            _ = retainedBlock
            guard buffers.count >= (planar ? 2 : 1) else { throw CaptureFailure.malformedAudio }
            for ch in 0..<2 {
                let buffer = buffers[planar ? ch : 0]
                let expectedChannels = planar ? 1 : 2
                guard buffer.mNumberChannels == UInt32(expectedChannels), buffer.mData != nil,
                      Int(buffer.mDataByteSize) >= frames * expectedChannels * bytesPerSample else {
                    throw CaptureFailure.malformedAudio
                }
            }
            for frame in 0..<frames {
                for ch in 0..<2 {
                    let raw = UnsafeRawPointer(buffers[planar ? ch : 0].mData!)
                    let offset = (planar ? frame : frame * 2 + ch) * bytesPerSample
                    let value: Double
                    if isFloat {
                        value = Double(raw.loadUnaligned(fromByteOffset: offset, as: Float.self))
                    } else {
                        value = Double(raw.loadUnaligned(fromByteOffset: offset, as: Int16.self)) / 32768
                    }
                    guard value.isFinite else { throw CaptureFailure.malformedAudio }
                    let clipped = max(-1.0, min(1.0, value))
                    let integer = Int16(max(-32768, min(32767, Int((clipped * 32768).rounded()))))
                    let bits = UInt16(bitPattern: integer)
                    output.append(UInt8(truncatingIfNeeded: bits))
                    output.append(UInt8(truncatingIfNeeded: bits >> 8))
                    if integer != 0 { nonzeroSamples += 1 }
                    peak = max(peak, abs(clipped))
                }
            }
        }
        try handle.seekToEnd()
        try handle.write(contentsOf: output)
        statistics.frames += Int64(frames)
        statistics.receivedBuffers += 1
        statistics.nonzeroSamples += nonzeroSamples
        statistics.peak = max(statistics.peak, peak)
        try updateHeader(handle)
        return statistics.frames >= Self.maximumFrames
    }

    func finish(reason: String) throws -> CaptureRecord {
        guard !closed else { return record }
        closed = true
        if let handle {
            try updateHeader(handle)
            try handle.synchronize()
            try handle.close()
        }
        handle = nil
        record.statistics = statistics
        record.finishedAt = Date()
        record.stopReason = reason
        let partial = try CaptureFiles.partialURL(for: record)
        let final = try CaptureFiles.audioURL(for: record)
        // moveItem refuses an existing destination; recordings are never overwritten.
        try FileManager.default.moveItem(at: partial, to: final)
        try CaptureFiles.write(record, pending: false)
        try? FileManager.default.removeItem(at: CaptureFiles.pendingURL(for: record))
        return record
    }

    private func updateHeader(_ handle: FileHandle) throws {
        try handle.seek(toOffset: 0)
        try handle.write(contentsOf: Self.header(frames: statistics.frames))
        try handle.seekToEnd()
    }

    static func header(frames: Int64) -> Data {
        let bytes = UInt32(frames * 4)
        var data = Data("RIFF".utf8)
        func u16(_ value: UInt16) { var v = value.littleEndian; withUnsafeBytes(of: &v) { data.append(contentsOf: $0) } }
        func u32(_ value: UInt32) { var v = value.littleEndian; withUnsafeBytes(of: &v) { data.append(contentsOf: $0) } }
        u32(36 + bytes); data.append(contentsOf: "WAVEfmt ".utf8)
        u32(16); u16(1); u16(2); u32(48_000); u32(192_000); u16(4); u16(16)
        data.append(contentsOf: "data".utf8); u32(bytes)
        return data
    }

    static func recover(_ url: URL, repairHeader: Bool = true) throws -> CaptureStatistics {
        let handle = try repairHeader ? FileHandle(forUpdating: url) : FileHandle(forReadingFrom: url)
        defer { try? handle.close() }
        let size = try handle.seekToEnd()
        guard size >= 44 else { throw CaptureFailure.malformedAudio }
        try handle.seek(toOffset: 0)
        let original = try handle.read(upToCount: 44) ?? Data()
        // Only repair the exact fixed PCM format written by this prototype.
        guard original.count == 44, original.prefix(4) == Data("RIFF".utf8),
              original.subdata(in: 8..<36) == header(frames: 0).subdata(in: 8..<36),
              original.subdata(in: 36..<40) == Data("data".utf8) else { throw CaptureFailure.malformedAudio }
        let frames = min(Int64((size - 44) / 4), maximumFrames)
        if repairHeader { try handle.truncate(atOffset: UInt64(44 + frames * 4)) }
        else {
            guard size == UInt64(44 + frames * 4), original == header(frames: frames) else {
                throw CaptureFailure.malformedAudio
            }
        }
        try handle.seek(toOffset: 44)
        var recovered = CaptureStatistics()
        recovered.frames = frames
        var remaining = frames * 4
        while remaining > 0 {
            let chunk = try handle.read(upToCount: min(65_536, Int(remaining))) ?? Data()
            guard !chunk.isEmpty, chunk.count % 2 == 0 else { throw CaptureFailure.malformedAudio }
            chunk.withUnsafeBytes { raw in
                for offset in stride(from: 0, to: chunk.count, by: 2) {
                    let value = Int16(littleEndian: raw.loadUnaligned(fromByteOffset: offset, as: Int16.self))
                    if value != 0 { recovered.nonzeroSamples += 1 }
                    recovered.peak = max(recovered.peak, abs(Double(value) / 32768))
                }
            }
            remaining -= Int64(chunk.count)
        }
        if repairHeader {
            try handle.seek(toOffset: 0)
            try handle.write(contentsOf: header(frames: frames))
            try handle.synchronize()
        }
        return recovered
    }
}
