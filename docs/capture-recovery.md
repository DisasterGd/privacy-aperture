# Capture recovery regression (1.0.3)

Windows Application Error events on 2026-09-08 recorded native access violations
(0xc0000005) in the 1.0.2 renderer. AcquireFrame reset duplication after
DXGI_ERROR_ACCESS_LOST, but dereferenced it on the next iteration even if
DuplicateOutput had failed. A locked/secure desktop can keep capture unavailable.

The renderer now checks for a missing duplication before every acquisition,
retries at 500 ms intervals, retains the previous blurred frame, and clears the
capture error only after acquiring a fresh frame. Existing protection settings
are not changed by recovery. This is not GPU-device-removal or multi-monitor
topology recovery.

Run `bin/PrivacyAperture.exe --capture-recovery-test artifacts/recovery.txt`.
This diagnostic resets the real duplication object on the renderer thread and
forces four E_ACCESSDENIED recreation results before permitting real recreation.
Three cycles include aperture and full-shield rendering. Assertions check the
error, paused capture counter, fresh captures after recovery, and renderer life.
Runtime and input diagnostics should also pass.

The simulation does not lock Windows or test credential entry. Manually verify
Win+L and unlock with protection on/off and full shield active; check the tray,
moving screen content, and first-input interception. Device reset, sleep/resume,
display reconfiguration, and remote-session changes require separate testing.
