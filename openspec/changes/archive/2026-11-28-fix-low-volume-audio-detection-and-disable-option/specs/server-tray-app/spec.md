## MODIFIED Requirements

### Requirement: Audio Issue Detection Controls
The server settings dialog SHALL provide, directly below the OBS game audio capture source dropdown and in this order from top to bottom:
1. `Enable audio issue detection` checkbox (default: enabled / checked)
2. An audio lag compensation window slider (labelled in seconds, range 0.0s to 3.0s, default 1.0s, step 0.1s)
3. `Simple audio issue detection` checkbox
4. An audio match tolerance slider (labelled in dB, range 0 to 40, default 20)

All four values SHALL be persisted in `stream-helper-server-settings.json` and applied live without restarting the application (existing settings files omitting `AudioIssueDetectionEnabled` SHALL default to `true`). When `Enable audio issue detection` is unchecked, controls (2)–(4) SHALL be disabled while preserving their saved values, the OBS game audio capture source dropdown SHALL remain enabled, the UDP audio telemetry receiver SHALL stop, OBS volume metering and scene-hierarchy checks SHALL be disabled, the correlation engine SHALL be disabled and reset, and any active `OBS sound capture issue` alert SHALL clear immediately while OBS capture device disconnected/muted alerts remain active. When `Enable audio issue detection` is checked and `Simple audio issue detection` is enabled, the audio lag compensation slider SHALL remain enabled and active, while the audio match tolerance slider SHALL be disabled.

#### Scenario: Control order and placement
- **WHEN** the server settings dialog is opened
- **THEN** `Enable audio issue detection` appears below the OBS audio capture dropdown, followed in order by the audio lag compensation slider, `Simple audio issue detection`, and the audio match tolerance slider, with at least 20 pixels of right margin preserved

#### Scenario: Disabling audio issue detection stops receiver and disables dependent controls
- **WHEN** the user unchecks `Enable audio issue detection` in server settings
- **THEN** `AudioIssueDetectionEnabled = false` is saved immediately to `stream-helper-server-settings.json`, the lag compensation slider, simple detection checkbox, and tolerance slider are disabled (preserving their saved values), the OBS audio capture source dropdown remains enabled, the UDP telemetry receiver stops, OBS `InputVolumeMeters` subscription is disabled, any active `OBS sound capture issue` alert clears immediately, and OBS capture device disconnected/muted monitoring continues

#### Scenario: Re-enabling audio issue detection restores controls and live detection
- **WHEN** the user re-checks `Enable audio issue detection` in server settings
- **THEN** `AudioIssueDetectionEnabled = true` is saved immediately, the lag slider and simple detection checkbox become enabled (and the tolerance slider is enabled unless simple detection is checked), OBS `InputVolumeMeters` subscription is re-enabled, and the UDP telemetry receiver and correlation engine resume live operation

#### Scenario: Legacy settings file defaults to enabled
- **WHEN** the server loads a `stream-helper-server-settings.json` file that does not contain `AudioIssueDetectionEnabled`
- **THEN** audio issue detection defaults to enabled (`true`)

#### Scenario: Enabling simple detection disables the slider
- **WHEN** audio issue detection is enabled and the user turns on `Simple audio issue detection`
- **THEN** the tolerance slider becomes disabled (grayed out) and is displayed at its maximum position, while the saved tolerance value in settings remains unchanged and the audio lag compensation slider remains enabled

#### Scenario: Disabling simple detection restores the slider
- **WHEN** audio issue detection is enabled and the user turns off `Simple audio issue detection`
- **THEN** the tolerance slider is enabled and returns to the previously saved tolerance value

#### Scenario: Lag compensation slider active in simple mode
- **WHEN** audio issue detection is enabled and the user enables `Simple audio issue detection`
- **THEN** the audio lag compensation slider remains enabled and adjustable, while the tolerance slider becomes disabled

#### Scenario: Settings reopened with simple detection on
- **WHEN** the dialog opens with audio issue detection enabled and simple detection saved as enabled
- **THEN** the tolerance slider is shown disabled at its maximum position, the saved tolerance value is preserved in settings, and the lag compensation slider is shown enabled with its saved value

#### Scenario: Slider adjusted
- **WHEN** the user moves the enabled tolerance slider
- **THEN** the new tolerance is saved immediately, its current dB value is shown in the label, and it is applied to the audio engine without restart

#### Scenario: Lag compensation slider adjusted
- **WHEN** the user moves the enabled audio lag compensation slider
- **THEN** the new lag window is saved immediately, its current value is displayed in seconds, and it is applied to the audio correlation engine without restart
