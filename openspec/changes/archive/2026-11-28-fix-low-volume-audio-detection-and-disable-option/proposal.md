## Why

Real-world streaming setups where OBS Studio audio is attenuated relative to the Gaming PC (such as OBS audio hovering around `-60` to `-54 dB` on the OBS volume meter) suffer from continuous false-positive `OBS sound capture issue` alerts—even when `Simple audio issue detection` is enabled and regardless of the configured `Audio lag compensation window`. Inspecting the codebase revealed three root causes:
1. `AudioCorrelationEngine.IngestObsAudioMeter` discards `peakDbfs` (`inputLevelsMul[1]`, which drives OBS's visible meter bars) and evaluates only `rmsDbfs` (`inputLevelsMul[0]`, typically 6–12 dB lower than peak) against `-60.0 dBFS`, causing audio visible at `-60` to `-54 dB` peak in OBS to register as digital silence (`< -60 dBFS`).
2. Both the client active threshold and the OBS silence threshold are `-60.0 dBFS`, leaving zero headroom for volume differences between the Gaming PC and OBS. In Full mode (`PearsonCorrelationEngine`), clamping OBS at `-60.0 dBFS` flattens attenuated OBS dynamics (breaking gain-invariant Pearson correlation $r$), and treating `< -60.0 dBFS` as `-100.0 dBFS` full signal loss turns slight attenuation into a sharp false-alert cliff.
3. `AudioCorrelationEngine.ResolveObsRmsForSilenceDetectionLocked` scans forward `(sampleTimeMs, sampleTimeMs + lagWindowMs]` immediately when client samples arrive—before future OBS meter events exist in real time—without a causal deferral queue or lookback allowance, rendering `Audio lag compensation window` ineffective in live operation.

Additionally, there is currently no setting on the Server (or in Client Single-PC mode) to disable audio issue detection entirely, forcing users who do not need audio correlation to pay ongoing CPU, network, and OBS WebSocket overhead (UDP telemetry reception, 20 Hz `InputVolumeMeters` events, active-scene hierarchy polling, correlation math, and Single-PC WASAPI loopback capture).

## What Changes

- **OBS Peak-Aware Effective Level & `-65 dBFS` Silence Threshold**: Evaluate OBS audio activity using `Math.Max(rmsDbfs, peakDbfs)` in `AudioCorrelationEngine` and lower `ConditionalSilenceDetector` default `ObsSilenceThresholdDbfs` from `-60.0` to `-65.0 dBFS` (keeping `ClientActiveThresholdDbfs` at `-60.0 dBFS`), so visible OBS meter movement (`-60` to `-54 dB`) reliably clears/prevents silence alerts while true OBS silence (`< -65.0 dBFS`) still triggers within 1.0s.
- **Gain-Attenuation Resilience in `PearsonCorrelationEngine`**: Clamp OBS samples at `-80.0 dBFS` (while keeping client clamping at `-60.0 dBFS`) when computing Pearson $r$ so attenuated OBS signals retain their dynamic envelope, and align the full-signal-loss cliff in `CalculateLaggedDifference` to `< -65.0 dBFS`.
- **Causal & Bidirectional Lag Compensation**: Update `AudioCorrelationEngine` to search OBS history across `[sampleTimeMs - leadAllowanceMs, sampleTimeMs + lagWindowMs]` (`leadAllowanceMs = Math.Min(500, lagWindowMs)`) and buffer active-client / silent-OBS samples in a bounded `_pendingSilenceReadings` queue (with a timer fallback) until `sampleTimeMs + lagWindowMs` elapses or non-silent OBS audio arrives.
- **Live Option to Disable Audio Issue Detection (`AudioIssueDetectionEnabled`)**: Add `AudioIssueDetectionEnabled` (default `true` for backward compatibility) to `ServerSettings` and `ClientSettings`, exposed via an `"Enable audio issue detection"` checkbox in `ServerSettingsForm` and `ClientSettingsForm` (Single-PC panel), persisted and applied immediately:
  - When disabled, `AudioCorrelationEngine` is disabled and reset (`HasSoundIssue` cleared, incoming meters/samples/packets ignored), `ObsMonitor` unsubscribes `InputVolumeMeters` (`65536`) live via OBS WebSocket v5 `Reidentify` (OpCode 3) (and omits it on `Identify`) and skips scene-hierarchy polling, Server stops `AudioTelemetryReceiver`, and Client in Single-PC mode stops `ClientAudioTelemetrySender` (WASAPI loopback), disables the Game Audio Monitoring controls in Single-PC mode (preserving their saved values), and suppresses `ObsSoundCaptureIssue`, `GameAudioNotSelected`, and `GameAudioNotFound` alerts.
  - OBS Game Audio Capture Source selection (`ObsAudioDevice`) and OBS capture source disconnected/muted monitoring (`ObsCaptureDeviceDisconnected`, `ObsCaptureDeviceMuted`) remain active.

## Capabilities

### New Capabilities
- None.

### Modified Capabilities
- `audio-telemetry-correlation`: Update conditional silence detection (OBS effective level `max(rms, peak)` and `-65.0 dBFS` silence threshold), Pearson cross-correlation (`-80.0 dBFS` OBS clamp floor and `-65.0 dBFS` signal-loss threshold), simple detection mode, bidirectional/causal lag compensation deferral, and add live enable/disable support.
- `server-obs-monitor`: Support live toggling of `InputVolumeMeters` (`65536`) subscription via `Identify` / `Reidentify` (OpCode 3) and skipping scene-hierarchy presence checks when audio metering is disabled, while preserving input enumeration and device missing/muted checks.
- `server-tray-app`: Add `"Enable audio issue detection"` checkbox above the audio lag compensation slider in `ServerSettingsForm`, persisting `AudioIssueDetectionEnabled` immediately, disabling dependent audio detection controls while keeping OBS capture source selection enabled, and toggling telemetry receiver, OBS volume metering, and correlation engine live.
- `client-tray-app`: Add `"Enable audio issue detection"` checkbox above the audio lag compensation slider in `ClientSettingsForm` Single-PC panel, persisting `AudioIssueDetectionEnabled` immediately, disabling dependent audio detection controls and Single-PC Game Audio Monitoring controls while preserving saved settings, toggling local WASAPI loopback capture, OBS volume metering, and correlation engine live, and suppressing local game audio / sound capture issue alerts when disabled.

## Impact

- **`StreamHelper.Shared`**:
  - `Audio/ConditionalSilenceDetector.cs`: Default `obsSilenceThresholdDbfs = -65.0` (keep `clientActiveThresholdDbfs = -60.0`).
  - `Audio/PearsonCorrelationEngine.cs`: `-80.0 dBFS` OBS clamp floor for Pearson $r$; `< -65.0 dBFS` signal-loss threshold in `CalculateLaggedDifference`.
  - `Audio/AudioCorrelationEngine.cs`: OBS effective level `Math.Max(rmsDbfs, peakDbfs)`, causal + bidirectional lag compensation (`_pendingSilenceReadings` + flush timer), `SetEnabled(bool)` live toggle and `IsEnabled` state.
  - `Audio/AudioTelemetryReceiver.cs`: `SetPort(int)` / conditional `Start()` support when audio issue detection is disabled.
  - `Obs/IObsMonitor.cs` & `Obs/ObsMonitor.cs`: `SetAudioMeteringEnabled(bool)` with conditional `Identify` subscriptions and live `Reidentify` (OpCode 3), gating `InputVolumeMeters` handling and `CheckAudioSourceScenePresenceAsync`.
  - `UI/AudioDetectionSettingsController.cs`: Optional master enable checkbox management with backward-compatible constructor overloads.
- **`StreamHelper.Server`**:
  - `Config/ServerSettings.cs`: `AudioIssueDetectionEnabled` (default `true`).
  - `UI/ServerSettingsForm.cs` & `ServerTrayApplicationContext.cs`: UI checkbox, layout adjustment, live enable/disable orchestration across receiver, OBS monitor, correlation engine, and alert flags.
- **`StreamHelper.Client`**:
  - `Config/ClientSettings.cs`: `AudioIssueDetectionEnabled` (default `true`).
  - `UI/ClientSettingsForm.cs` & `ClientTrayApplicationContext.cs`: Single-PC UI checkbox, adaptive control disabling, live enable/disable orchestration across telemetry sender, OBS monitor, correlation engine, and alert flags.
- **`StreamHelper.Tests`**:
  - Update existing audio correlation tests impacted by causal lag deferral and `-65 dBFS` OBS silence threshold; add unit/integration tests for `-60..-54 dB` OBS peak detection, volume-attenuated Pearson correlation, causal lag deferral, OBS `Reidentify`, Server/Single-PC disable persistence/UI/resource isolation, and legacy JSON defaults.
- **Documentation**:
  - `README.md`: Update audio detection business logic, thresholds, causal lag compensation, and `Enable audio issue detection` setting documentation per `AGENTS.md`.
