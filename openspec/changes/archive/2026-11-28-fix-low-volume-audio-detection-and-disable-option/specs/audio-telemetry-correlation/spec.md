## MODIFIED Requirements

### Requirement: Conditional Silence Detection
The correlation engine SHALL evaluate OBS audio activity using the effective OBS level (`max(rmsDbfs, peakDbfs)`) and trigger a `sound issue` alert if the gaming PC detects active audio (`RMS > -60.0 dBFS`) continuously for 1 second (10 readings at 100ms) while the corresponding OBS audio source effective level remains below the OBS silence threshold (`< -65.0 dBFS`) across the configured **audio lag compensation window**. Whenever the OBS audio source captures non-silent audio (effective level `>= -65.0 dBFS`), the silence detector SHALL immediately reset its consecutive counter and clear any active silence alert regardless of whether the gaming PC audio is currently above or below `-60.0 dBFS`. If the gaming PC audio volume is at or below `-60.0 dBFS` while OBS is also silent (`< -65.0 dBFS`), the silence detector SHALL suppress alert generation and decay any partial counter (`-2` per silent reading).

#### Scenario: Quiet OBS audio visible on meter at -60 to -54 dB clears and suppresses silence alerts
- **WHEN** gaming PC audio is active (`RMS > -60.0 dBFS`) and OBS audio exhibits visible meter movement (`peak >= -60.0 dBFS`, e.g., `-60` to `-54 dBFS`) even when OBS RMS is slightly lower (`-62` to `-65 dBFS`)
- **THEN** the engine evaluates the effective OBS level (`>= -65.0 dBFS`), suppresses `sound issue` alerts, and immediately clears any active silence alert in both Simple and Full modes

#### Scenario: Game audio active while OBS is silent
- **WHEN** client telemetry indicates RMS exceeds `-60.0 dBFS` continuously for 1 second (10 readings) and the OBS capture source effective level (`max(rmsDbfs, peakDbfs)`) remains below `-65.0 dBFS` across the entire configured lag compensation window
- **THEN** the engine triggers `sound issue` with tooltip "OBS sound capture issue" and activates the sound issue tray and overlay visuals in both Single-PC and Dual-PC modes

#### Scenario: Game audio is naturally quiet
- **WHEN** game audio volume on the gaming PC is at or below `-60.0 dBFS` (such as during silent menus or loading screens)
- **THEN** the silence detector suppresses alert generation, preventing false positive alarms

#### Scenario: OBS audio arrives within lag compensation window
- **WHEN** client audio is active (`> -60.0 dBFS`) and OBS effective level reaches or exceeds `-65.0 dBFS` within the configured lag compensation window
- **THEN** the silence detector treats the audio as captured and does not trigger a silence alert

#### Scenario: Active silence alert clears when OBS captures audio during quiet client periods
- **WHEN** a silence alert is active and OBS captures non-silent audio (`max(rmsDbfs, peakDbfs) >= -65.0 dBFS`)
- **THEN** the silence detector immediately resets its counter and clears the `sound issue` alert

### Requirement: Pearson Cross-Correlation Anomaly Detection
The correlation engine SHALL maintain a rolling time-series window of gaming PC telemetry (`RMS`) and OBS audio meter effective levels (`max(rmsDbfs, peakDbfs)`), clamping client samples at `-60.0 dBFS` and OBS samples at `-80.0 dBFS` when computing Pearson's correlation coefficient ($r$) across the configured audio lag compensation range. A low correlation SHALL only be treated as a mismatch when the directional attenuation (how much quieter OBS is relative to the gaming PC on active client samples `> -60.0 dBFS`, with silent OBS samples `< -65.0 dBFS` evaluated as full signal loss relative to `-100.0 dBFS`) also exceeds the configured **audio match tolerance** (in dB) and OBS is not actively clamped against a limiter ceiling (`>= -15.0 dBFS`) during loud client audio (`>= -25.0 dBFS`). The tolerance SHALL be user-configurable, default to `20 dB`, and range from `0` to `40 dB`. When OBS is capturing non-silent audio (`>= -65.0 dBFS`) and signals either correlate ($r \ge 0.5$), remain within the configured attenuation tolerance (including when OBS is louder than the gaming PC), or reflect limiter compression at high volume, any active correlation issue alert SHALL be cleared and instantaneous silence alerts SHALL be suppressed.

#### Scenario: Attenuated OBS audio preserves correlation dynamics
- **WHEN** gaming PC audio fluctuates between `-45` and `-30 dBFS` and OBS captures the same audio attenuated by 18 dB (effective levels `-63` to `-48 dBFS`, within the default `20 dB` tolerance)
- **THEN** clamping OBS at `-80.0 dBFS` preserves the envelope variation for Pearson correlation ($r \ge 0.5$) and does not trigger a false `sound issue`

#### Scenario: Audio dynamic mismatch detection
- **WHEN** client audio exhibits dynamic variance (variance > `1.0 dB`), the maximum Pearson correlation across the lag range remains low ($r < 0.5$) for 1 consecutive second (10 active readings), and the OBS signal is attenuated below the gaming PC signal by more than the configured tolerance (or OBS is completely silent `< -65.0 dBFS` while client audio is `> -60.0 dBFS`)
- **THEN** the engine triggers `sound issue` with tooltip "OBS sound capture issue"

#### Scenario: Audio signals correlate successfully
- **WHEN** dynamic game audio captured by OBS matches client telemetry with $r \ge 0.5$ within the configured lag window
- **THEN** the engine marks audio health as normal and clears any active `sound issue` alert

#### Scenario: Low correlation within tolerance
- **WHEN** the maximum Pearson correlation is low ($r < 0.5$) and OBS effective levels (`>= -65.0 dBFS`) are either louder than the gaming PC or attenuated by no more than the configured tolerance
- **THEN** the engine does not trigger a correlation `sound issue` and clears any active alert

#### Scenario: Silence alert not suppressed when OBS is completely silent
- **WHEN** Full detection mode is active, client audio is active (`> -60.0 dBFS`), and OBS effective level remains below `-65.0 dBFS`
- **THEN** correlation evaluation does not suppress the conditional silence detector's `sound issue` alert

#### Scenario: Tolerance changed at runtime
- **WHEN** the user changes the audio match tolerance in the server settings (Dual-PC mode) or client settings (Single-PC mode)
- **THEN** the new value is applied to subsequent evaluations without restarting the application, in both Single-PC and Dual-PC modes

### Requirement: Simple Audio Issue Detection Mode
When `Simple audio issue detection` is enabled, the correlation engine SHALL skip the correlation and RMS-difference evaluation entirely and SHALL report a `sound issue` only when gaming PC audio is active (`> -60.0 dBFS`) while OBS effective capture level (`max(rmsDbfs, peakDbfs)`) remains silent (`< -65.0 dBFS`) across the configured audio lag compensation window (the conditional silence detection rules). Toggling `Simple audio issue detection` on or off SHALL immediately reset both the conditional silence detector and Pearson correlation engine states, pending sample buffers, and active alert timestamps. The mode SHALL be disabled by default and applied live in both Single-PC and Dual-PC modes.

#### Scenario: Game audio active while OBS captures nothing in simple mode
- **WHEN** simple detection is enabled, gaming PC audio is active (`RMS > -60.0 dBFS`) for 1 consecutive second (10 readings) and OBS effective level remains below `-65.0 dBFS` across the configured lag compensation window
- **THEN** the engine triggers `sound issue` with tooltip "OBS sound capture issue"

#### Scenario: Mismatched but non-silent capture in simple mode
- **WHEN** simple detection is enabled, gaming PC audio is active (`RMS > -60.0 dBFS`), and OBS captures sound with effective level `>= -65.0 dBFS` (such as `-60` to `-54 dBFS` on the OBS meter) within the configured lag compensation window, even if its dynamics differ from the gaming PC signal
- **THEN** the engine does not report a `sound issue`

#### Scenario: Simple mode toggled off
- **WHEN** simple detection is disabled again
- **THEN** both silence and correlation detectors, pending buffers, and the last issue timestamp are reset immediately, and correlation and tolerance-based evaluation resume using the saved tolerance value

### Requirement: Audio Lag Compensation Window
The correlation engine SHALL support a user-configurable audio lag compensation window (ranging from `0.0` to `3.0` seconds, default `1.0` second, in `0.1s` increments). The lag window SHALL define the bidirectional lookback (`min(500ms, lagWindow)`) and forward lookahead (`lagWindow`) horizon `[sampleTime - leadAllowance, sampleTime + lagWindow]` when resolving OBS meter samples relative to gaming PC timestamps in both Simple and Full detection modes, and in both Single-PC and Dual-PC modes. When a client sample arrives before its forward lag horizon (`sampleTime + lagWindow`) has elapsed on the local clock and no non-silent OBS meter reading (`>= -65.0 dBFS`) has yet been observed in the window, the engine SHALL defer silence evaluation for that sample in a bounded pending queue until `sampleTime + lagWindow` elapses (flushed on subsequent OBS meters, client samples, or a timer fallback) or until a non-silent OBS meter reading arrives.

#### Scenario: Runtime adjustment of lag compensation window
- **WHEN** the user updates the audio lag compensation window in settings
- **THEN** the new lag window is applied immediately to subsequent evaluations without restarting the application

#### Scenario: Delay compensation for capture card latency
- **WHEN** gaming PC audio starts at time $T$ while OBS capture audio is delayed by 800ms (arriving at $T + 800\text{ms}$ with effective level `>= -65.0 dBFS`) and the lag compensation window is configured to `1.0s` or higher
- **THEN** the correlation engine defers silence evaluation for in-flight samples until $T + \text{lagWindow}$, resolves the delayed OBS audio upon arrival, and does not trigger spurious `sound issue` alerts in either Single-PC or Dual-PC mode

#### Scenario: Deferred silence samples trigger after lag window expires with no OBS audio
- **WHEN** gaming PC audio is continuously active (`> -60.0 dBFS`) for 1 second, OBS remains completely silent (`< -65.0 dBFS`) or emits no meters past `sampleTime + lagWindow`, and the configured lag window elapses
- **THEN** the deferred samples are flushed into the silence detector and the `sound issue` alert activates

## ADDED Requirements

### Requirement: Disabling Audio Issue Detection
The audio correlation subsystem SHALL support enabling and disabling audio issue detection at runtime (defaulting to enabled). When audio issue detection is disabled, the correlation engine SHALL immediately reset all sample queues, pending deferral buffers, and expiration timers, clear any active `sound issue` state, and ignore incoming OBS meter readings, client readings, and UDP telemetry packets without performing correlation or silence computations. On the Server, disabling audio issue detection SHALL stop the UDP audio telemetry receiver from listening on or processing incoming telemetry packets; in Client Single-PC mode, disabling audio issue detection SHALL stop local WASAPI loopback audio capture and suppress `GameAudioNotSelected`, `GameAudioNotFound`, and `ObsSoundCaptureIssue` alerts.

#### Scenario: Disabling audio issue detection stops correlation and clears active alerts
- **WHEN** an active `sound issue` alert is present and audio issue detection is disabled at runtime
- **THEN** the correlation engine immediately clears `sound issue`, discards buffered telemetry and OBS meter history, and ignores subsequent meter and telemetry inputs

#### Scenario: Server stops receiving audio telemetry when disabled
- **WHEN** audio issue detection is disabled in Server settings (or on Server startup with it disabled)
- **THEN** the Server stops the UDP audio telemetry receiver and performs zero audio correlation work until re-enabled

#### Scenario: Single-PC Client stops WASAPI loopback capture when disabled
- **WHEN** audio issue detection is disabled in Client Single-PC mode
- **THEN** local WASAPI loopback capture is stopped, `GameAudioNotSelected` / `GameAudioNotFound` / `ObsSoundCaptureIssue` alerts are suppressed, and re-enabling resumes capture and detection live (if Game Audio Monitoring is enabled)
