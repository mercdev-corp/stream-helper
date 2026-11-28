## MODIFIED Requirements

### Requirement: Single PC Audio Issue Detection Controls
In Single PC mode, the client settings dialog SHALL provide, directly below the OBS game audio capture source dropdown and in this order from top to bottom:
1. `Enable audio issue detection` checkbox (default: enabled / checked)
2. An audio lag compensation window slider (labelled in seconds, range 0.0s to 3.0s, default 1.0s, step 0.1s)
3. `Simple audio issue detection` checkbox
4. An audio match tolerance slider (labelled in dB, range 0 to 40, default 20)

All four values SHALL be persisted in `stream-helper-client-settings.json` and applied live to the in-process subsystems without restarting (existing settings files omitting `AudioIssueDetectionEnabled` SHALL default to `true`). When `Enable audio issue detection` is unchecked in Single PC mode, controls (2)–(4) AND the `Enable Game Audio Monitoring` checkbox and Game Audio Output dropdown SHALL be disabled while preserving all saved values, the OBS game audio capture source dropdown SHALL remain enabled, local WASAPI loopback capture SHALL stop, OBS volume metering and scene-hierarchy checks SHALL be disabled, the correlation engine SHALL be disabled and reset, and `OBS sound capture issue`, `Game audio not selected`, and `Game audio not found` alerts SHALL be suppressed (while OBS capture device disconnected/muted alerts remain active). Switching to Dual PC mode SHALL keep `Enable Game Audio Monitoring` and Game Audio Output dropdown enabled and operational for Dual PC telemetry independent of Single PC's `AudioIssueDetectionEnabled` setting. When `Enable audio issue detection` is checked and `Simple audio issue detection` is enabled, the audio lag compensation slider SHALL remain enabled and active, while the audio match tolerance slider SHALL be disabled.

#### Scenario: Single PC control order and placement
- **WHEN** the client settings dialog is opened in Single PC mode
- **THEN** `Enable audio issue detection` appears below the OBS audio capture dropdown, followed in order by the audio lag compensation slider, `Simple audio issue detection`, and the tolerance slider, with at least 20 pixels of right margin preserved

#### Scenario: Disabling audio issue detection in Single PC mode stops local audio capture and disables controls
- **WHEN** the user unchecks `Enable audio issue detection` in Single PC mode
- **THEN** `AudioIssueDetectionEnabled = false` is saved immediately to `stream-helper-client-settings.json`, the lag compensation slider, simple detection checkbox, tolerance slider, `Enable Game Audio Monitoring` checkbox, and Game Audio Output dropdown are disabled (preserving their saved values), the OBS audio source dropdown remains enabled, local WASAPI loopback capture stops, OBS `InputVolumeMeters` subscription is disabled, any active `OBS sound capture issue` / `Game audio not selected` / `Game audio not found` alerts clear, and OBS capture device disconnected/muted monitoring continues

#### Scenario: Re-enabling audio issue detection in Single PC mode restores controls and live detection
- **WHEN** the user re-checks `Enable audio issue detection` in Single PC mode
- **THEN** `AudioIssueDetectionEnabled = true` is saved immediately, the lag slider, simple detection checkbox, `Enable Game Audio Monitoring` checkbox, and Game Audio Output dropdown are re-enabled (and the tolerance slider is enabled unless simple detection is checked), OBS `InputVolumeMeters` subscription is re-enabled, and local WASAPI loopback capture restarts if `Enable Game Audio Monitoring` is checked

#### Scenario: Switching from Single PC with detection disabled to Dual PC mode
- **WHEN** `AudioIssueDetectionEnabled` is `false` in Single PC mode and the user switches to Dual PC mode
- **THEN** `Enable Game Audio Monitoring` and the Game Audio Output dropdown become enabled again in Dual PC mode and Dual PC telemetry behaves according to `GameAudioMonitoringEnabled`

#### Scenario: Legacy settings file defaults to enabled
- **WHEN** the client loads a `stream-helper-client-settings.json` file that does not contain `AudioIssueDetectionEnabled`
- **THEN** audio issue detection defaults to enabled (`true`)

#### Scenario: Enabling simple detection disables the slider in Single PC mode
- **WHEN** audio issue detection is enabled and the user turns on `Simple audio issue detection` in Single PC mode
- **THEN** the tolerance slider becomes disabled (grayed out) and is displayed at its maximum position, while the saved tolerance value in settings remains unchanged and the lag compensation slider remains enabled

#### Scenario: Disabling simple detection restores the slider in Single PC mode
- **WHEN** audio issue detection is enabled and the user turns off `Simple audio issue detection` in Single PC mode
- **THEN** the tolerance slider is enabled and returns to the previously saved tolerance value

#### Scenario: Lag compensation slider active in simple mode
- **WHEN** audio issue detection is enabled and the user enables `Simple audio issue detection` in Single PC mode
- **THEN** the audio lag compensation slider remains enabled and adjustable, while the tolerance slider becomes disabled

#### Scenario: Single PC settings reopened with simple detection on
- **WHEN** the dialog opens in Single PC mode with audio issue detection enabled and simple detection saved as enabled
- **THEN** the tolerance slider is shown disabled at its maximum position, the saved tolerance value is preserved in settings, and the lag compensation slider is shown enabled with its saved value

#### Scenario: Single PC tolerance slider adjusted
- **WHEN** the user moves the enabled slider in Single PC mode
- **THEN** the new tolerance is saved immediately, its current dB value is shown in the label, and it is applied to the local audio engine without restart

#### Scenario: Single PC lag compensation slider adjusted
- **WHEN** the user moves the audio lag compensation slider in Single PC mode
- **THEN** the new lag window is saved immediately, its current value is displayed in seconds, and it is applied to the local audio engine without restart
