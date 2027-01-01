import Foundation
import Combine
import SwiftUI
import AVFoundation
@preconcurrency import ScreenCaptureKit

@MainActor
final class CaptureController: NSObject, ObservableObject, SCStreamDelegate, AVAudioPlayerDelegate {
    enum Phase: String {
        case idle, choosing, starting, recording, stopping, stopFailed
        var busy: Bool { self != .idle }
    }
    @Published var selectedSource: TestSource = .youtube
    @Published private(set) var phase: Phase = .idle
    @Published private(set) var status = "Choose a test source, then start the system capture picker."
    @Published private(set) var statistics = CaptureStatistics()
    @Published private(set) var elapsed = 0.0
    @Published private(set) var recordings: [CaptureRecord] = []
    @Published private(set) var playingID: UUID?

    private final class ActiveCapture {
        let id: UUID
        let stream: SCStream
        let sink: CaptureSink
        var stopping = false
        var systemConfirmedStopped = false
        init(id: UUID, stream: SCStream, sink: CaptureSink) {
            self.id = id; self.stream = stream; self.sink = sink
        }
    }
    private var active: ActiveCapture?
    private var pendingSource = TestSource.youtube.rawValue
    private var player: AVAudioPlayer?
    private var playbackSessionActive = false
    private var pickerAttempt: CapturePickerAttempt?

    override init() {
        super.init()
        reloadRecordings()
    }

    func requestCapture() {
        guard phase == .idle else { return }
        guard stopPlayback() else { return }
        statistics = CaptureStatistics(); elapsed = 0
        pendingSource = selectedSource.rawValue
        phase = .choosing
        status = "Approve full-display capture in the system picker, then switch to \(pendingSource) and play audio. Only app audio is saved."
        var configuration = SCContentSharingPickerConfiguration()
        configuration.showsMicrophoneControl = false
        configuration.showsCameraControl = false
        configuration.allowsChangingSelectedContent = false
        let picker = SCContentSharingPicker.shared
        let attempt = CapturePickerAttempt(owner: self)
        pickerAttempt = attempt
        picker.add(attempt)
        picker.defaultConfiguration = configuration
        picker.isActive = true
        // Full-display selection is required for other apps; never presentForCurrentApplication().
        picker.present()
    }

    fileprivate func pickerUpdated(id: UUID, filter: SCContentFilter, stream: SCStream?) async {
        guard pickerAttempt?.id == id else { return }
        await begin(filter: filter, changedStream: stream, attemptID: id)
    }

    fileprivate func pickerCancelled(id: UUID, stream: SCStream?) async {
        guard pickerAttempt?.id == id else { return }
        if phase == .choosing && active == nil {
            phase = .idle; status = "Capture selection canceled. No recording started."
            clearPickerAttempt()
        } else if let stream, stream === active?.stream {
            await stop(reason: "System capture selection canceled.")
        }
    }

    fileprivate func pickerFailed(id: UUID, message: String) async {
        guard pickerAttempt?.id == id else { return }
        if active != nil { await stop(reason: "System picker failed: \(message)") }
        else {
            phase = .idle; status = "System picker failed: \(message)"
            clearPickerAttempt()
        }
    }

    private func clearPickerAttempt() {
        let picker = SCContentSharingPicker.shared
        if let pickerAttempt { picker.remove(pickerAttempt) }
        pickerAttempt = nil
        picker.isActive = false
    }

    private func begin(filter: SCContentFilter, changedStream: SCStream?, attemptID: UUID) async {
        if let changedStream, changedStream === active?.stream {
            await stop(reason: "Capture source changed. Start a new test to keep its source label accurate.")
            return
        }
        guard phase == .choosing, active == nil, pickerAttempt?.id == attemptID else { return }
        phase = .starting
        let record = CaptureRecord(id: attemptID, selectedTestSource: pendingSource, startedAt: Date(),
            systemVersion: UIDevice.current.systemVersion, deviceFamily: UIDevice.current.model)
        do {
            let sink = try CaptureSink(record: record) { [weak self] event in
                Task { @MainActor in self?.receive(event, sessionID: record.id) }
            }
            let configuration = SCStreamConfiguration()
            configuration.capturesAudio = true
            configuration.captureMicrophone = false
            configuration.excludesCurrentProcessAudio = true
            configuration.sampleRate = 48_000
            configuration.channelCount = 2
            let stream = SCStream(filter: filter, configuration: configuration, delegate: self)
            try stream.addStreamOutput(sink, type: .audio, sampleHandlerQueue: sink.queue)
            let session = ActiveCapture(id: record.id, stream: stream, sink: sink)
            active = session
            // No playAndRecord session: it would request/use microphone or interrupt the source.
            try await stream.startCapture()
            guard active === session, phase == .starting else {
                do {
                    try await stream.stopCapture()
                    session.systemConfirmedStopped = true
                    if active === session {
                        await stop(reason: "Capture interrupted during startup.", systemAlreadyStopped: true)
                    } else { _ = await sink.finish(reason: "Capture interrupted during startup.") }
                } catch {
                    if active === session && !session.stopping {
                        phase = .stopFailed
                        status = "Capture started after an interruption and iOS did not confirm Stop: \(error.localizedDescription). Retry Stop or use the system recording control."
                    }
                }
                return
            }
            phase = .recording
            status = "Recording app audio for up to 30 seconds. Switch to \(record.selectedTestSource) and play it; microphone is off."
            sink.startDeadline()
        } catch {
            if active?.id == record.id { await stop(reason: "Capture start failed: \(error.localizedDescription)", systemAlreadyStopped: true) }
            else if active == nil && phase == .starting && pickerAttempt?.id == record.id {
                phase = .idle; status = "Capture start failed: \(error.localizedDescription)"
                clearPickerAttempt()
                reloadRecordings()
            }
        }
    }

    private func receive(_ event: SinkEvent, sessionID: UUID) {
        guard active?.id == sessionID else { return }
        switch event {
        case .progress(let stats, let elapsed): self.statistics = stats; self.elapsed = elapsed
        case .limitReached:
            Task { guard active?.id == sessionID else { return }; await stop(reason: "30-second capture limit reached.") }
        case .failed(let message):
            Task { guard active?.id == sessionID else { return }; await stop(reason: "Audio writer failed: \(message)") }
        }
    }

    func stop(reason: String = "Stopped by user.", systemAlreadyStopped: Bool = false) async {
        if phase == .choosing && active == nil {
            clearPickerAttempt()
            phase = .idle; status = "Capture selection canceled."
            return
        }
        guard let session = active else { return }
        if systemAlreadyStopped { session.systemConfirmedStopped = true }
        guard !session.stopping else { return }
        session.stopping = true; phase = .stopping
        var stopError: String?
        if !session.systemConfirmedStopped {
            do { try await session.stream.stopCapture() }
            catch { stopError = error.localizedDescription }
        }
        let result = await session.sink.finish(reason: reason)
        guard active === session else { return }
        switch result {
        case .success(let record):
            statistics = record.statistics
            status = "\(reason) \(record.signalDescription)"
        case .failure(let error):
            status = "Recording finalization failed: \(error.localizedDescription). Any incomplete audio remains in Captures for recovery."
        }
        reloadRecordings()
        if let stopError, !session.systemConfirmedStopped {
            // Preserve the stream reference and keep Start disabled until the OS confirms Stop.
            session.stopping = false; phase = .stopFailed
            status += " iOS did not confirm capture ended: \(stopError). Retry Stop or use the system recording control."
        } else {
            active = nil; phase = .idle
            clearPickerAttempt()
        }
    }

    nonisolated func stream(_ stream: SCStream, didStopWithError error: any Error) {
        let message = error.localizedDescription
        Task { @MainActor [weak self] in
            guard let self, self.active?.stream === stream else { return }
            // This delegate is the OS confirmation that this stream has stopped already.
            await self.stop(reason: "System stopped capture: \(message)", systemAlreadyStopped: true)
        }
    }

    func recoverInterrupted() {
        guard phase == .idle else { return }
        do {
            let count = try CaptureFiles.recoverInterrupted()
            status = count == 0 ? "No interrupted recordings to recover." : "Recovered \(count) interrupted recording(s). Listen before using them."
            reloadRecordings()
        } catch { status = "Recovery stopped: \(error.localizedDescription). Existing files remain available in Captures." }
    }

    func reloadRecordings() {
        do { recordings = try CaptureFiles.list() }
        catch { status = "Could not read saved recordings: \(error.localizedDescription)" }
    }

    func play(_ record: CaptureRecord) {
        guard phase == .idle else { return }
        if playingID == record.id { stopPlayback(); return }
        guard stopPlayback() else { return }
        guard record.statistics.frames > 0 else { status = "No audio frames were received for this test."; return }
        do {
            let audioSession = AVAudioSession.sharedInstance()
            try audioSession.setCategory(.playback, mode: .default)
            try audioSession.setActive(true)
            playbackSessionActive = true
            let player = try AVAudioPlayer(contentsOf: CaptureFiles.audioURL(for: record))
            player.delegate = self
            guard player.prepareToPlay(), player.play() else { throw CaptureFailure.malformedAudio }
            self.player = player; playingID = record.id
        } catch { stopPlayback(); status = "Playback failed: \(error.localizedDescription)" }
    }

    @discardableResult
    func stopPlayback() -> Bool {
        player?.stop(); player = nil; playingID = nil
        if playbackSessionActive {
            do {
                try AVAudioSession.sharedInstance().setActive(false, options: .notifyOthersOnDeactivation)
                playbackSessionActive = false
            } catch {
                status = "Could not release this app's playback audio session: \(error.localizedDescription). Capture has not started; try again."
                return false
            }
        }
        return true
    }

    nonisolated func audioPlayerDidFinishPlaying(_ player: AVAudioPlayer, successfully flag: Bool) {
        Task { @MainActor [weak self] in
            guard let self, self.player === player else { return }
            self.stopPlayback()
        }
    }

    nonisolated func audioPlayerDecodeErrorDidOccur(_ player: AVAudioPlayer, error: (any Error)?) {
        let message = error?.localizedDescription ?? "Unknown audio decode error."
        Task { @MainActor [weak self] in
            guard let self, self.player === player else { return }
            self.stopPlayback(); self.status = "Playback failed: \(message)"
        }
    }
}

/// A generation-specific observer prevents already queued callbacks from an old picker
/// attempt from changing the next test's state or source label.
@MainActor
private final class CapturePickerAttempt: NSObject, SCContentSharingPickerObserver {
    let id = UUID()
    weak var owner: CaptureController?
    init(owner: CaptureController) { self.owner = owner; super.init() }

    nonisolated func contentSharingPicker(_ picker: SCContentSharingPicker,
        didUpdateWith filter: SCContentFilter, for stream: SCStream?) {
        Task { @MainActor [weak self] in
            guard let self else { return }
            await owner?.pickerUpdated(id: id, filter: filter, stream: stream)
        }
    }

    nonisolated func contentSharingPicker(_ picker: SCContentSharingPicker, didCancelFor stream: SCStream?) {
        Task { @MainActor [weak self] in
            guard let self else { return }
            await owner?.pickerCancelled(id: id, stream: stream)
        }
    }

    nonisolated func contentSharingPickerStartDidFailWithError(_ error: any Error) {
        let message = error.localizedDescription
        Task { @MainActor [weak self] in
            guard let self else { return }
            await owner?.pickerFailed(id: id, message: message)
        }
    }
}
