## Context

See [proposal.md](./proposal.md) for motivation and [specs/](./specs/) for behavioral contracts.

Currently, `AudioCorrelationEngine`, `ConditionalSilenceDetector`, and `PearsonCorrelationEngine` in `StreamHelper.Shared/Audio/` are shared by `StreamHelper.Server` (Dual-PC mode via `AudioTelemetryReceiver`) and `StreamHelper.Client` (Single-PC mode via `ClientAudioTelemetrySender`). Meanwhile, `ObsMonitor` unconditionally subscribes to OBS WebSocket v5 `InputVolumeMeters` (`65536`) on `Identify`, checks active-scene hierarchy on every 1-second poll, and emits `AudioMeterUpdated(rmsDbfs, peakDbfs)` to `AudioCorrelationEngine`.

Three implementation gaps cause false `OBS sound capture issue` alerts on low-volume OBS audio (`-60` to `-54 dB`) and prevent resource-free disabling:
1. `AudioCorrelationEngine.IngestObsAudioMeter(rmsDbfs, peakDbfs, timestamp)` ignores `peakDbfs` completely and stores/evaluates only `rmsDbfs`.
2. `ConditionalSilenceDetector` uses `-60.0 dBFS` for both client active threshold and OBS silence threshold, while `PearsonCorrelationEngine` clamps OBS samples at `-60.0 dBFS` and treats `< -60.0 dBFS` as `-100.0 dBFS` full signal loss.
3. `AudioCorrelationEngine.ResolveObsRmsForSilenceDetectionLocked` performs an instantaneous forward lookup `(sampleTimeMs, sampleTimeMs + lagWindowMs]` when client samples arrive—without a lookback window or causal pending deferral queue—so in real time, delayed OBS meters have not arrived yet.
4. Neither `ServerSettings` / `ClientSettings`, `ObsMonitor`, `AudioCorrelationEngine`, nor the tray contexts provide a master toggle to disable audio issue detection and its underlying OBS/network/WASAPI workloads.

## Goals / Non-Goals

**Goals:**
- Detect OBS audio activity accurately when OBS volume meters show movement in the `-60` to `-54 dB` range despite lower RMS or positive/negative volume gain offsets relative to the Gaming PC.
- Ensure `Audio lag compensation window` works reliably in real-time streaming (both Single-PC and Dual-PC) without false positives during delayed OBS capture, while preserving deterministic behavior in synchronous tests.
- Provide a live-applied, persisted `AudioIssueDetectionEnabled` option (default `true`) on Server and Client Single-PC mode that eliminates unnecessary CPU, UDP telemetry, OBS WebSocket `InputVolumeMeters` traffic, scene polling, and Single-PC WASAPI loopback capture when disabled, while keeping OBS capture device missing/muted monitoring intact.

**Non-Goals:**
- Adding a manual user-facing dBFS silence threshold slider (thresholds are calibrated automatically).
- Modifying the UDP binary wire protocol (`AudioTelemetryPacket` remains unchanged).
- Disabling OBS capture source selection or OBS device missing/muted alerts when `AudioIssueDetectionEnabled` is `false`.

## Decisions

### Decision 1: OBS Effective Level (`max(rms, peak)`) and `-65.0 dBFS` OBS Silence Threshold
- **Choice**: Compute an effective OBS level `double effectiveObsDbfs = Math.Max(rmsDbfs, peakDbfs)` in `AudioCorrelationEngine.IngestObsAudioMeter` and store it in `_latestObsRmsDbfs` and `_obsMeterHistory`. Lower `ConditionalSilenceDetector`'s default `obsSilenceThresholdDbfs` from `-60.0` to `-65.0` while keeping `clientActiveThresholdDbfs = -60.0`.
- **Rationale**: In OBS Studio, the visible mixer bar and `inputLevelsMul[1]` represent peak amplitude, whereas `inputLevelsMul[0]` (magnitude/RMS) typically sits 6–12 dB lower. When OBS audio moves around `-60` to `-54 dB` on the meter, its RMS can easily sit at `-62` to `-72 dBFS`. Using `max(rmsDbfs, peakDbfs)` with a `-65.0 dBFS` OBS silence floor provides a clean 5 dB margin below `-60 dBFS` so quiet OBS audio is recognized as active while disconnected/silent OBS feeds (`-100 dBFS`) still fail deterministically within 1.0s.
- **Alternatives Considered**:
  - Adding a user-configurable OBS silence threshold slider: rejected per user preference to fix detection automatically without extra UI clutter.
  - Using `peakDbfs` alone: `Math.Max(rmsDbfs, peakDbfs)` is safer because synthetic/test callers or edge sources that pass `peak < rms` still behave monotonically.

### Decision 2: `-80.0 dBFS` OBS Correlation Floor & `-65.0 dBFS` Full-Signal-Loss Alignment in `PearsonCorrelationEngine`
- **Choice**:
  - Keep client clamping at `-60.0 dBFS` (`Math.Max(-60.0, clientArr[i])`), but clamp OBS samples at `-80.0 dBFS` (`Math.Max(-80.0, obsArr[i])`) when computing Pearson $r$ inside `PearsonCorrelationEngine.AddSamples`.
  - In `PearsonCorrelationEngine.CalculateLaggedDifference`, align the silent-OBS full-signal-loss branch from `o < -60.0` to `o < obsSilenceThresholdDbfs` (`-65.0` by default, configurable/defaulted to `-65.0`).
- **Rationale**: Pearson correlation is gain-invariant ($r(X, X - 20) = 1.0$), *unless* one signal is clipped at a `-60.0 dBFS` floor while the other varies between `-55` and `-40 dBFS`. Lowering the OBS floor to `-80.0 dBFS` preserves envelope shape for attenuated OBS audio (within `ToleranceDb`) so $r$ stays high (`>= 0.5`), and aligning the signal-loss cliff to `-65.0 dBFS` prevents `-63 dBFS` attenuated OBS signals from suddenly jumping to a `-100 dBFS` penalty.
- **Alternatives Considered**: Removing clamping completely on OBS samples (rejected: `-100.0 dBFS` digital silence spikes in OBS would introduce 40 dB artificial jumps in variance/correlation).

### Decision 3: Causal + Bidirectional Lag Compensation Queue & Flush Timer
- **Choice**:
  - In `AudioCorrelationEngine`, search `_obsMeterHistory` across `[sampleTimeMs - leadAllowanceMs, sampleTimeMs + lagWindowMs]` where `leadAllowanceMs = Math.Min(500, lagWindowMs)` (supporting both slight clock lead and capture delay).
  - When a client reading arrives at `sampleTimeMs`, if any OBS reading in `[sampleTimeMs - leadAllowanceMs, sampleTimeMs + lagWindowMs]` is `>= ObsSilenceThresholdDbfs` (`-65.0 dBFS`), feed `(clientRmsDbfs, matchedObsDbfs)` to `_silenceDetector` immediately.
  - Otherwise, if `_obsMeterHistory` has not yet reached `sampleTimeMs + lagWindowMs` AND `nowMs < sampleTimeMs + lagWindowMs` AND OBS meters are actively arriving (not stale `> 1500ms`), enqueue `(clientRmsDbfs, sampleTimeMs)` into a bounded `_pendingSilenceReadings` queue (capped at e.g. 100 entries) instead of immediately failing `_silenceDetector`.
  - Flush `_pendingSilenceReadings` whenever:
    1. `IngestObsAudioMeter` receives a non-silent reading (`effectiveObsDbfs >= -65.0`): discard pending readings (or resolve any overlapping window) and reset `_silenceDetector` immediately.
    2. `IngestObsAudioMeter` receives a silent reading with `obsMs`: flush entries whose `sampleTimeMs + lagWindowMs <= obsMs`.
    3. `ProcessClientReading` / `ProcessTelemetryPacket` runs or a lightweight flush timer fires at `oldestSampleTimeMs + lagWindowMs` (handling the case where OBS stops sending `InputVolumeMeters` altogether): flush expired entries whose `nowMs >= sampleTimeMs + lagWindowMs` against the resolved OBS level in their window.
  - Keep Pearson correlation feeding aligned samples synchronously (Pearson already searches lags `[minLagSteps..maxLagSteps]`).
- **Rationale**: Fixes the real-time causal paradox where `Simple` mode previously failed before OBS's delayed audio arrived, making the `Audio lag compensation window` slider genuinely effective in live gameplay. Existing synchronous unit tests that pre-populate `_obsMeterHistory` up to `T + delayMs` continue to resolve immediately; tests that push real-time timestamps with `lagWindowSeconds > 0` without advancing time beyond `lagWindow` will wait for `lagWindow` (or pass `lagWindowSeconds: 0.0` / advance timestamps).
- **Alternatives Considered**: Purely retrospective lookup (shifts timestamps back by `lagWindow`, delaying recovery and breaking synchronous tests that pass `obs` at `T + delay`).

### Decision 4: Live Disable Support Across `ObsMonitor`, `AudioCorrelationEngine`, `AudioTelemetryReceiver`, and Hosts
- **Choice**:
  - **`ObsMonitor` / `IObsMonitor`**:
    - Add `bool AudioMeteringEnabled` (default `true`) and `void SetAudioMeteringEnabled(bool enabled)` (with default interface implementation on `IObsMonitor` so test mocks remain compatible).
    - Compute subscription mask via helper `GetEventSubscriptions(bool audioMeteringEnabled)`: `1 | 4 | 8 | 64 | 65536` (`65613`) when enabled, `1 | 4 | 8 | 64` (`77`) when disabled.
    - `HandleHello` uses the current mask on `Identify` (OpCode 1).
    - When `SetAudioMeteringEnabled` changes state while `_isConnected == true`, send OBS WebSocket v5 `Reidentify` (`{ "op": 3, "d": { "eventSubscriptions": mask } }`) via `SendRawAsync` without disconnecting or dropping OBS stats/mute monitoring.
    - When disabled: `HandleVolumeMeters` returns immediately without raising `AudioMeterReceived`; `CheckAudioSourceScenePresenceAsync` skips `GetCurrentProgramScene` / `GetSceneItemList` / `GetGroupSceneItemList` RPCs and ensures `_isAudioSourceInCurrentScene = true`.
    - `RefreshAudioInputsAsync` and `CheckTargetAudioDeviceAsync` continue running normally so `ObsCaptureDeviceDisconnected` and `ObsCaptureDeviceMuted` remain fully functional.
  - **`AudioCorrelationEngine`**:
    - Add `bool IsEnabled` (default `true`) and `void SetEnabled(bool enabled)`.
    - When set to `false`: `Reset()` (clearing `_obsMeterHistory`, `_pendingSilenceReadings`, `_silenceDetector`, `_correlationEngine`, `_lastAudioIssueTime`, disarming `_expirationTimer` and flush timer, and raising `SoundIssueChanged(false)` if active). While disabled, `IngestObsAudioMeter`, `ProcessClientReading`, `ProcessTelemetryPacket`, and `EvaluateSoundIssue` return early without allocating or computing.
  - **`AudioTelemetryReceiver`**:
    - Add `SetPort(int newPort)` (updates `_port` without calling `Start()`) alongside existing `Rebind(int newPort)` (or gate `Rebind` in Server context on `AudioIssueDetectionEnabled && !IsPaused`) so changing the broadcast port while detection is disabled does not accidentally start the UDP telemetry listener.
  - **`ServerTrayApplicationContext` & `ClientTrayApplicationContext`**:
    - Server: On startup, pause/resume, port change, and live toggle of `AudioIssueDetectionEnabled`, gate `_telemetryReceiver.Start()` / `Stop()`, `_obsMonitor.SetAudioMeteringEnabled(enabled)`, and `_correlationEngine.SetEnabled(enabled)`.
    - Client (Single-PC): On startup, mode switch, pause/resume, game-audio toggle, and live toggle of `AudioIssueDetectionEnabled`, gate `_obsMonitor.SetAudioMeteringEnabled(enabled)`, `_correlationEngine.SetEnabled(enabled)`, and `_telemetrySender`: if `AudioIssueDetectionEnabled` is `false` in Single-PC mode, stop `_telemetrySender` and suppress `GameAudioNotSelected` / `GameAudioNotFound` / `ObsSoundCaptureIssue` in `UpdateAllStates()`. Switching back to Dual-PC mode leaves `_telemetrySender` controlled solely by `GameAudioMonitoringEnabled`.

### Decision 5: Settings Persistence & UI Layout (`AudioDetectionSettingsController`, `ServerSettingsForm`, `ClientSettingsForm`)
- **Choice**:
  - Add `public bool AudioIssueDetectionEnabled { get; set; } = true;` to both `ServerSettings` and `ClientSettings`. Because C# property initializer is `true` and JSON deserialization omits missing properties, legacy settings files without this key automatically default to `true`.
  - Extend `AudioDetectionSettingsController` with an optional `CheckBox? enableDetectionCheckBox` and `Action<bool>? saveDetectionEnabled`, `Action<bool>? onDetectionEnabledChanged` (keeping existing constructors delegating with `null` so all existing tests compile unchanged). When `enableDetectionCheckBox` is unchecked, the controller disables `_lagTrackBar`, `_checkBox` (`Simple audio issue detection`), and `_trackBar` (`Audio match tolerance`) while keeping their saved values intact; when re-checked, it enables `_lagTrackBar` and `_checkBox` and restores `_trackBar.Enabled = !_checkBox.Checked`.
  - Place `_chkEnableAudioDetection` (`"Enable audio issue detection"`) immediately below `_cboObsAudio` in both `ServerSettingsForm` and `ClientSettingsForm` (`_pnlSinglePc`), shifting the lag slider, simple checkbox, and tolerance slider downward and updating form/panel heights while preserving the 20 px right margin.
  - In `ClientSettingsForm`, when `Mode == ClientMode.SinglePc`, synchronize `_chkGameAudio.Enabled = enabled` and `_cboGameAudioOutput.Enabled = enabled` (leaving `_chkGameAudio.Checked` and saved device IDs untouched); when `Mode == ClientMode.DualPc`, always keep `_chkGameAudio.Enabled = true` and `_cboGameAudioOutput.Enabled = true`.

## Risks / Trade-offs

- **[Risk] Existing synchronous unit tests with `lagWindowSeconds > 0` expect instant `HasSoundIssue == true` without advancing time past `lagWindowSeconds`** -> **Mitigation**: Identify and update affected tests in `AudioTelemetryAndCorrelationTests.cs` (e.g., passing `lagWindowSeconds: 0.0` where instant zero-latency firing is being tested, or advancing sample/OBS timestamps past `lagWindowSeconds` where lag compensation expiration is tested), and ensure tests covering `-65 dBFS` vs `-60 dBFS` reflect the calibrated OBS threshold.
- **[Risk] Unsubscribing `InputVolumeMeters` via `Reidentify` on older/mock OBS WebSocket servers** -> **Mitigation**: `Reidentify` (OpCode 3) is part of the official OBS WebSocket v5.0.0 protocol specification; additionally, `ObsMonitor.HandleVolumeMeters` explicitly guards on `_audioMeteringEnabled` so even if an OBS server continues emitting `InputVolumeMeters`, events are discarded with negligible cost. Update `MockObsWebSocketServer` in `ObsMonitorTests` to handle OpCode 3 (`Reidentify`) so we can integration-test live subscription updates end-to-end.
- **[Risk] Lowering OBS silence threshold to `-65.0 dBFS` could treat low analog line noise (`-64 dBFS`) as valid audio** -> **Mitigation**: Modern digital game capture / WASAPI sources produce `-100 dBFS` (or `< -80 dBFS`) when muted/disconnected/not capturing; `-65.0 dBFS` only catches genuine quiet audio (`-60..-54 dB` peak) that is clearly visible on OBS's meter, while keeping true capture failures reliably detected.
