import Foundation
import CoreMedia
@preconcurrency import ScreenCaptureKit

enum SinkEvent: Sendable {
    case progress(CaptureStatistics, Double)
    case limitReached
    case failed(String)
}

/// ScreenCaptureKit delivers app audio on this queue even while SwiftUI is in the background.
/// The sink never stores video or microphone output and never sends media over a network.
final class CaptureSink: NSObject, SCStreamOutput, @unchecked Sendable {
    let queue = DispatchQueue(label: "com.ringtonemenow.captureprobe.audio", qos: .userInitiated)
    private let writer: PCM16WaveWriter
    private let event: @Sendable (SinkEvent) -> Void
    private var timer: DispatchSourceTimer?
    private var startedUptime = 0.0
    private var accepting = true
    private var requestedStop = false
    private var completion: Result<CaptureRecord, Error>?

    init(record: CaptureRecord, event: @escaping @Sendable (SinkEvent) -> Void) throws {
        writer = try PCM16WaveWriter(record: record)
        self.event = event
        super.init()
    }

    func startDeadline() {
        queue.async { [self] in
            guard accepting else { return }
            startedUptime = ProcessInfo.processInfo.systemUptime
            let timer = DispatchSource.makeTimerSource(queue: queue)
            timer.schedule(deadline: .now(), repeating: .milliseconds(250))
            timer.setEventHandler { [weak self] in
                guard let self, self.accepting else { return }
                let elapsed = ProcessInfo.processInfo.systemUptime - self.startedUptime
                self.event(.progress(self.writer.statistics, elapsed))
                if elapsed >= 30 { self.requestLimitStop() }
            }
            self.timer = timer
            timer.resume()
        }
    }

    func stream(_ stream: SCStream, didOutputSampleBuffer sampleBuffer: CMSampleBuffer,
                of outputType: SCStreamOutputType) {
        // Never treat .screen or .microphone delivery as app-audio evidence.
        guard outputType == .audio, accepting else { return }
        do {
            if try writer.append(sampleBuffer) { requestLimitStop() }
        } catch {
            accepting = false
            timer?.cancel(); timer = nil
            event(.failed(error.localizedDescription))
        }
    }

    private func requestLimitStop() {
        guard !requestedStop else { return }
        requestedStop = true
        accepting = false
        timer?.cancel(); timer = nil
        event(.progress(writer.statistics, min(30, ProcessInfo.processInfo.systemUptime - startedUptime)))
        event(.limitReached)
    }

    func finish(reason: String) async -> Result<CaptureRecord, Error> {
        await withCheckedContinuation { continuation in
            queue.async { [self] in
                accepting = false
                timer?.cancel(); timer = nil
                if let completion { continuation.resume(returning: completion); return }
                let result = Result { try writer.finish(reason: reason) }
                completion = result
                continuation.resume(returning: result)
            }
        }
    }
}
