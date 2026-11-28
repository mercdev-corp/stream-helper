## 1. Shared Audio Detection & Correlation (`StreamHelper.Shared/Audio`)

- [x] 1.1 Update `ConditionalSilenceDetector` default `obsSilenceThresholdDbfs` from `-60.0` to `-65.0` (keeping `clientActiveThresholdDbfs = -60.0` and `consecutiveReadingsRequired = 10`) and verify via `ConditionalSilenceDetector` unit tests that OBS levels `>= -65.0 dBFS` suppress/clear alerts while `< -65.0 dBFS` triggers after 10 readings.
- [x] 1.2 Update `PearsonCorrelationEngine` to clamp OBS samples at `-80.0 dBFS` (keeping client clamping at `-60.0 dBFS`) for correlation calculation and align `CalculateLaggedDifference` silent-OBS full-signal-loss check to `< -65.0 dBFS`; verify with unit tests covering attenuated OBS envelopes (`-63` to `-48 dBFS` vs `-45` to `-30 dBFS`).
- [x] 1.3 Update `AudioCorrelationEngine.IngestObsAudioMeter` to compute effective OBS level `Math.Max(rmsDbfs, peakDbfs)` for `_latestObsRmsDbfs`, `_obsMeterHistory`, and immediate silence recovery (`>= -65.0 dBFS`); verify via unit tests that OBS peak `-60` to `-54 dBFS` with lower RMS (`-65` to `-72 dBFS`) clears and suppresses silence alerts in both Simple and Full modes.
- [x] 1.4 Implement causal + bidirectional lag compensation in `AudioCorrelationEngine` (`[sampleTimeMs - leadAllowanceMs, sampleTimeMs + lagWindowMs]` with `leadAllowanceMs = Math.Min(500, lagWindowMs)`, bounded `_pendingSilenceReadings` queue, and flush on `IngestObsAudioMeter`, incoming client samples, and flush timer); verify with real-time delayed OBS tests (0.0s vs 1.0s–3.0s lag window) in both Simple and Full modes.
- [x] 1.5 Add `IsEnabled` / `SetEnabled(bool enabled)` to `AudioCorrelationEngine` (default `true`; when disabled, immediately resets state, clears `HasSoundIssue`, disarms timers, and ignores incoming meters/readings/packets); verify via unit tests.
- [x] 1.6 Add `SetPort(int newPort)` to `AudioTelemetryReceiver` so port updates while audio detection is disabled do not start UDP listening; verify in `ServerNetworkingAndSettingsTests`.

## 2. OBS Monitor Live Metering Toggle (`StreamHelper.Shared/Obs`)

- [x] 2.1 Add `bool AudioMeteringEnabled => true` and `void SetAudioMeteringEnabled(bool enabled) { }` to `IObsMonitor`, and implement them in `ObsMonitor` using `GetEventSubscriptions(bool)` (`65613` vs `77`) on `Identify` (OpCode 1) and live `Reidentify` (OpCode 3) when connected.
- [x] 2.2 Gate `ObsMonitor.HandleVolumeMeters` and `CheckAudioSourceScenePresenceAsync` on `_audioMeteringEnabled` (setting `_isAudioSourceInCurrentScene = true` when disabled) while keeping `RefreshAudioInputsAsync` and `CheckTargetAudioDeviceAsync` active; verify in `ObsMonitorTests` with `MockObsWebSocketServer` supporting OpCode 3 `Reidentify`.

## 3. Shared Settings UI Controller (`StreamHelper.Shared/UI`)

- [x] 3.1 Extend `AudioDetectionSettingsController` with an optional master enable `CheckBox` and callbacks (`saveDetectionEnabled`, `onDetectionEnabledChanged`), preserving existing constructors; when unchecked, disable lag slider, simple detection checkbox, and tolerance slider while preserving their saved values, and restore their enabled state when re-checked. Verify in `AudioDetectionSettingsControllerTests`.

## 4. Server Integration (`StreamHelper.Server`)

- [x] 4.1 Add `public bool AudioIssueDetectionEnabled { get; set; } = true;` to `ServerSettings` (including logging in `Load`/`Save`), ensuring legacy JSON files without the property default to `true`; verify with serialization tests.
- [x] 4.2 Add `"Enable audio issue detection"` checkbox (`_chkEnableAudioDetection`) to `ServerSettingsForm` immediately below `_cboObsAudio`, shift dependent controls downward while preserving the 20px right margin, wire it to `AudioDetectionSettingsController` with immediate save + live callback, and keep `_cboObsAudio` enabled when unchecked.
- [x] 4.3 Wire `AudioIssueDetectionEnabled` in `ServerTrayApplicationContext` on startup, pause/resume, port rebind, and live settings toggle to control `_correlationEngine.SetEnabled(...)`, `_obsMonitor.SetAudioMeteringEnabled(...)`, `_telemetryReceiver.Start()`/`Stop()`/`SetPort(...)`, and `ObsSoundCaptureIssue` alert evaluation (keeping `ObsCaptureDeviceDisconnected` and `ObsCaptureDeviceMuted` active); verify with server integration tests.

## 5. Client Single-PC Integration (`StreamHelper.Client`)

- [x] 5.1 Add `public bool AudioIssueDetectionEnabled { get; set; } = true;` to `ClientSettings` (including logging in `Load`/`Save`), ensuring legacy JSON files without the property default to `true`; verify with serialization tests.
- [x] 5.2 Add `"Enable audio issue detection"` checkbox (`_chkEnableAudioDetection`) to `ClientSettingsForm` Single-PC panel immediately below `_cboObsAudio`, shift dependent controls downward, adjust `_pnlSinglePc` height and 20px right margin, wire it to `AudioDetectionSettingsController` with immediate save + live callback, and disable/re-enable `_chkGameAudio` and `_cboGameAudioOutput` only while in Single-PC mode (always enabled in Dual-PC mode).
- [x] 5.3 Wire `AudioIssueDetectionEnabled` in `ClientTrayApplicationContext` on startup, mode switch, pause/resume, game-audio toggle, and live settings toggle in Single-PC mode to control `_correlationEngine.SetEnabled(...)`, `_obsMonitor.SetAudioMeteringEnabled(...)`, `_telemetrySender.Start()`/`Stop()`, and suppression of `ObsSoundCaptureIssue`, `GameAudioNotSelected`, and `GameAudioNotFound` alerts (without affecting Dual-PC mode); verify with client Single-PC/Dual-PC tests.

## 6. Automated Tests & Documentation Verification (`StreamHelper.Tests` & `README.md`)

- [x] 6.1 Update any existing tests in `AudioTelemetryAndCorrelationTests.cs` affected by causal lag deferral and `-65 dBFS` OBS silence threshold, and add new tests for `-60..-54 dBFS` OBS peak detection, volume attenuation correlation, causal lag compensation, live OBS `Reidentify`, Server/Single-PC disable toggle, and legacy JSON defaults; run `dotnet test` and confirm 100% pass.
- [x] 6.2 Update `README.md` (per `AGENTS.md`) to accurately document OBS peak-aware effective level, `-65 dBFS` OBS silence threshold, `-80 dBFS` OBS correlation floor, causal/bidirectional lag compensation, and the new `Enable audio issue detection` setting in Server and Single-PC Client modes.
