import SwiftUI

@main
@MainActor
struct CaptureProbeApp: App {
    @StateObject private var controller = CaptureController()
    @Environment(\.scenePhase) private var scenePhase

    var body: some Scene {
        WindowGroup {
            CaptureView(controller: controller)
                .onChange(of: scenePhase) { _, phase in
                    if phase == .active { controller.reloadRecordings() }
                    else if phase == .background && controller.phase == .idle { controller.stopPlayback() }
                    // Capture deliberately continues in the background after system consent.
                }
        }
    }
}

struct CaptureView: View {
    @ObservedObject var controller: CaptureController

    var body: some View {
        NavigationStack {
            List {
                Section {
                    Text("Test recording audio from another app before using it in RingToneMeNow.")
                    Text("Only app audio is saved on this device. The microphone stays off.")
                        .font(.callout).foregroundStyle(.secondary)
                }
                Section("Start a recording test") {
                    Picker("Test source label", selection: $controller.selectedSource) {
                        ForEach(TestSource.allCases) { source in Text(source.rawValue).tag(source) }
                    }.disabled(controller.phase.busy)
                    Text("This label names your test. Full-display capture does not filter to that app; other audible apps may also be included.")
                        .font(.caption).foregroundStyle(.secondary)
                    Button("Start 30-second audio capture", systemImage: "record.circle") {
                        controller.requestCapture()
                    }.disabled(controller.phase.busy)
                    if controller.phase.busy {
                        Button(controller.phase == .stopFailed ? "Retry Stop" : "Stop capture", systemImage: "stop.circle", role: .destructive) {
                            Task { await controller.stop() }
                        }.disabled(controller.phase == .stopping)
                    }
                    Text(controller.status).font(.callout).accessibilityIdentifier("captureStatus")
                }
                Section("How to test") {
                    Text("1. Start capture and approve the system's full-display recording picker.")
                    Text("2. Switch to the source app and play the audio you want to test.")
                    Text("3. Return here to stop, or wait for the 30-second limit. Then play the saved file to check it.")
                    Text("Some apps or content may not deliver recordable audio. Silence alone does not tell us why.")
                        .font(.caption).foregroundStyle(.secondary)
                }
                Section("Current capture evidence") {
                    LabeledContent("State", value: controller.phase.rawValue)
                    LabeledContent("Wall time", value: String(format: "%.1f seconds", controller.elapsed))
                    LabeledContent("App audio received", value: String(format: "%.3f seconds", controller.statistics.seconds))
                    LabeledContent("Audio buffers", value: "\(controller.statistics.receivedBuffers)")
                    LabeledContent("Nonzero PCM samples", value: "\(controller.statistics.nonzeroSamples)")
                    LabeledContent("Peak", value: String(format: "%.6f", controller.statistics.peak))
                    Text("Nonzero samples show a signal was delivered. Listen to verify its source.")
                        .font(.caption).foregroundStyle(.secondary)
                }
                Section("Saved recording tests") {
                    if controller.recordings.isEmpty {
                        Text("No finalized recordings yet.").foregroundStyle(.secondary)
                    }
                    ForEach(controller.recordings) { record in
                        VStack(alignment: .leading, spacing: 8) {
                            Text(record.selectedTestSource).font(.headline)
                            Text(record.startedAt.formatted(date: .abbreviated, time: .standard))
                                .font(.caption).foregroundStyle(.secondary)
                            Text(String(format: "%.3f seconds · 48 kHz stereo WAV", record.statistics.seconds))
                            Text(record.signalDescription).font(.callout)
                            if record.recovered { Text("Recovered file").font(.caption).foregroundStyle(.orange) }
                            Text(record.stopReason).font(.caption).foregroundStyle(.secondary)
                            HStack(spacing: 20) {
                                Button(controller.playingID == record.id ? "Stop" : "Play",
                                    systemImage: controller.playingID == record.id ? "stop.fill" : "play.fill") {
                                    controller.play(record)
                                }
                                if let audio = try? CaptureFiles.audioURL(for: record) {
                                    ShareLink(item: audio) { Label("Share WAV", systemImage: "square.and.arrow.up") }
                                }
                            }.buttonStyle(.borderless).disabled(controller.phase.busy)
                            if let details = try? CaptureFiles.detailsURL(for: record) {
                                ShareLink(item: details) { Text("Share test details") }
                                    .buttonStyle(.borderless).font(.caption).disabled(controller.phase.busy)
                            }
                        }.padding(.vertical, 5)
                    }
                }
                Section("Interrupted recordings") {
                    Button("Recover interrupted recordings") { controller.recoverInterrupted() }
                        .disabled(controller.phase.busy)
                    Text("Saved WAVs, test details and incomplete files are in Files → On My iPhone/iPad → RingTone Capture → Captures. Recovery never replaces a completed audio file.")
                        .font(.caption).foregroundStyle(.secondary)
                }
            }
            .navigationTitle("RingTone Capture")
        }
    }
}
