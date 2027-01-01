# iPhone USB handoff assessment

Status updated on 1 November 2026. Phone observations are from 28 October; the Windows folder and Desktop-launch fixes were qualified on 1 November. The intended product is an **owned Unity iPhone companion**, used with the Windows app. The user has no Mac. GarageBand is a possible compatibility fallback, not a required product dependency.

The user confirmed **iOS 27**, an unlocked phone, and accepting **Trust This Computer**. Apple Devices is installed on Windows, recognizes the phone, and lists GarageBand under Files. GarageBand is installed on the phone. No owned companion app, cloud build project or paid service has been created, and no ringtone has been registered or selected by the agent.

The user attempted transfers but could not open the resulting files, then reported deleting the failed phone copies. Apple Devices still displayed a zero-byte entry and a GarageBand File Transfer folder showing 1.6 MB. Saving that folder back to `Recovery/PhoneReadback-20261028-2212` produced an empty folder. This does not establish a valid transferred audio file. The original Windows recording, short exports and saved session remain intact.

Later Windows testing confirmed that the packaged Codex launch context virtualizes the app's AppData location: a logical path visible to the app can be unavailable to an external Explorer window, while the files exist under the package's `LocalCache\LocalLow` directory. The installed Preview 0.2.2 now resolves that physical directory before opening Explorer, and the actual folder button passed. The **RingToneMeNow Preview** Desktop shortcut was launched through Windows Explorer outside Codex, restored the original recording/history and manual range, saved a new valid short MP3, and opened its folder. Use that configured shortcut for the existing data; unconfigured direct-executable launches are not covered. The recording files were preserved without migration.

Whether a wrong Windows namespace contributed to the earlier zero-byte phone entry is **unverified**; the Windows fix does not establish the cause of the phone failure. A fresh transfer and readback comparison are still required. No new phone transfer, GarageBand import or ringtone registration was verified during the Windows qualification. See [Preview 0.2.2 validation](Update-v0.2.2.md).

## Observed Windows state

The connected phone is present as **Apple iPhone**, class **WPD**, status **OK**, problem code **0**. Its portable-device service is `WUDFWpdMtp`, provided by Microsoft, driver version `10.0.26100.9711`. Device identifiers and serial numbers are intentionally omitted.

The initial host checks found no Apple Devices or iTunes installation. Subsequent device observation found **Apple Mobile Device USB Composite Device**, class USBDevice, status OK, and the installed Apple Devices client displayed the phone and its File Sharing apps. The earlier software inventory is historical; it does not describe the installed client at the latest testing checkpoint.

| Stage | Evidence available now |
| --- | --- |
| Export a short audio file on Windows | WAV and MP3 export are implemented and independently decoded in offline tests |
| Recognize a connected USB device | Confirmed by healthy WPD and Apple USB composite entries |
| Establish an Apple device session with trust approval | User accepted Trust; Apple Devices displayed the phone and File Sharing apps |
| Transfer a usable audio file into an iPhone app | User attempted it; no valid phone copy or successful GarageBand import verified |
| Register a custom iOS ringtone | Not verified |
| Select the tone for calls or a contact | Not verified |

A WPD/DCIM listing is therefore insufficient evidence of a ringtone installation path. The current RingToneMeNow Windows app exports audio; it has no implemented Apple USB pairing, phone file-transfer or tone-registration feature.

## File transfer into an owned companion

Apple documents **Apple Devices** as its Windows device-management app and provides [installation instructions through Microsoft Store](https://support.apple.com/guide/devices-windows/mchl5ded2763/windows). That client is now installed on this computer.

The phone appeared in Apple Devices during testing. Keep it unlocked and connected with a data-capable USB cable for the next transfer check; pairing and device state must be checked again when testing resumes. [Apple recognition guidance](https://support.apple.com/en-us/108643), [unlocked-device and trust guidance](https://support.apple.com/guide/devices-windows/mchld88ac7da/windows).

Apple's USB **File Sharing** workflow selects the phone, opens **Files**, selects a compatible app and adds a file to that app. A Files section is available only when a supported file-sharing app is installed. The file belongs to the selected app's sharing area; copying it there does not register a system ringtone. [Apple File Sharing instructions](https://support.apple.com/en-us/120402).

An owned iPhone app can expose its Documents directory through Apple's documented `UIFileSharingEnabled` setting. With `LSSupportsOpeningDocumentsInPlace`, its documents can also appear in Files. This provides a supported foundation for receiving Windows-exported loops into the companion, subject to building, installing and testing the actual app. [Apple file-sharing key](https://developer.apple.com/documentation/bundleresources/information-property-list/uifilesharingenabled), [Apple Files integration guidance](https://developer.apple.com/documentation/fileprovider).

Use a RingToneMeNow loop of at most **29 seconds**. WAV preserves the rendered PCM without another lossy encode; MP3 is also importable. Neither exported format is currently an AAC/M4R output from this app.

## Native ringtone action: promising, still to qualify

Two independent app developers advertise a native ringtone handoff on iOS 26 or newer. MusicToRingtone describes a **Use as Ringtone** action and lists an older-iOS GarageBand route. iRingtone's version notes also state that its iOS 26+ route no longer requires GarageBand. These are the developers' primary descriptions, hosted on the App Store; they are not Apple API documentation or tests on this connected phone. [MusicToRingtone developer listing](https://apps.apple.com/us/app/musictoringtone/id1490766352), [iRingtone developer listing](https://apps.apple.com/us/app/iringtone-spotify-youtube/id1593052590).

A bounded search of current Apple Support and Apple Developer documentation did not locate an official specification for that iOS 26 ringtone action's file formats, availability rules or callable API. Apple's general sharing documentation does support presenting `UIActivityViewController` with file data, and states that available actions depend on the shared content. [Apple sharing API guidance](https://developer.apple.com/documentation/uikit/collaborating-and-sharing-copies-of-your-data).

The proposed companion should receive a short loop, preview it locally and present the native sharing interface through an iOS bridge. On an eligible phone, the user could choose the system ringtone action if offered. This remains an implementation hypothesis on the confirmed iOS 27 phone: verify the accepted file type, whether the action appears from the app and Files, whether it registers the tone, and whether the user can select it for normal incoming calls. No private API, forced activity identifier or silent system-setting change is assumed.

If that native action works on the user's iOS version, GarageBand need not participate. The Windows app currently produces WAV and MP3; AAC/M4R encoding and an iOS share bridge are not implemented. The native action's accepted output format must be tested rather than inferred from its label.

## Building the owned iPhone app without a personal Mac

The reusable PCM analysis and loop-rendering code can serve a Unity iPhone companion. Native file import, its Files/Documents integration and the system share interface would still need iOS-specific implementation and qualification.

Unity's iOS pipeline generates an Xcode project, then Xcode builds the final app. A local final build requires macOS. Unity documents Build Automation as a cloud alternative for a developer without a Mac, so owning Mac hardware is not a product requirement; access to a supported remote Mac/Xcode build environment remains necessary. [Unity 6000.6 iOS build process](https://docs.unity.com/en-us/engine/6000.6/manual/platform-specific/iphone/ios-building-and-delivering/build-process).

The resulting device app needs legitimate Apple signing and provisioning. Apple documents a free Personal Team for Xcode testing with short-lived profiles, and Developer Program distribution through registered devices, TestFlight or the App Store. A Windows source build alone does not supply those signing or distribution steps. No build service or account has been configured here. [Apple Personal Team limits](https://developer.apple.com/help/account/basics/about-your-developer-account/), [Apple distribution guidance](https://developer.apple.com/documentation/xcode/distributing-your-app-for-beta-testing-and-releases).

The intended outcome is a tone selectable for **normal cellular calls**. `CXProviderConfiguration.ringtoneSound` configures a CallKit provider's incoming-call sound; `UNNotificationSound` configures an app notification's sound. Their documented scopes do not establish registration of a normal system ringtone. Playing a preview or an app-controlled call/notification sound is therefore a different acceptance check. [Apple CallKit ringtone property](https://developer.apple.com/documentation/callkit/cxproviderconfiguration/ringtonesound), [Apple notification sound API](https://developer.apple.com/documentation/usernotifications/unnotificationsound).

## Documented GarageBand compatibility fallback

GarageBand remains an officially documented option if the native action is unavailable or cannot be qualified on the target iOS version. It is not required for a companion whose native ringtone handoff succeeds.

Apple documents GarageBand's computer-file import and its WAV/MP3 support, while its current detailed computer walkthrough uses a Mac. Applying the generic Windows File Sharing route to GarageBand is an integration step to verify if that fallback is chosen. [GarageBand import guide](https://support.apple.com/guide/garageband-iphone/import-audio-and-midi-files-chsab9d208e/ios).

For the next compatibility check, use one known short WAV from Windows. In Apple Devices choose **Files → GarageBand → Add File**. Before testing import, select the received entry and use **Save** to copy it back into a new Windows folder; compare its byte count and hash with the original. Apple documents both transfer directions. A zero-byte row or successful local export alone is insufficient proof of a usable phone copy. [Apple File Sharing instructions](https://support.apple.com/en-us/120402).

Once that copy is verified, open a GarageBand song and use **Tracks → Loop Browser → Files**; accept **Move Files** if prompted, then drag the audio onto the track at the beginning. Set the song section length to **Automatic** so the entire file imports. Opening raw audio from the My Songs project browser is a different route and has not been ruled out as the earlier failure path. GarageBand accepts WAV and MP3, including the existing 48 kHz files, and converts imports to 44.1 kHz/16-bit itself. A 44.1 kHz compatibility copy is therefore an optional diagnostic, not an established codec fix. [Apple GarageBand import guide](https://support.apple.com/guide/garageband-iphone/import-audio-and-midi-files-chsab9d208e/ios).

In GarageBand's My Songs browser, share the project as a **Ringtone**, name it and export it. Apple permits up to **30 seconds** and offers automatic shortening for longer material. After export, **Use sound as** can choose the standard ringtone or assign it to a contact. These on-device steps register and select the tone; transferring the source audio is an earlier stage. [Apple custom-ringtone instructions](https://support.apple.com/en-us/120692).

The first end-to-end qualification should verify each stage separately: trusted device access, the selected loop reaches the chosen receiving app, native or fallback ringtone registration completes, the tone becomes selectable and the user confirms it. No stage should be inferred from the success of the preceding stage. Smooth PCM looping in RingToneMeNow also does not establish gapless repetition by the iOS ringtone player.
