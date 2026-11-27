# Tobii Eye Tracker 5 Center Fix

A single-file Windows launcher for Tobii Eye Tracker 5 users who feel a bump or slowdown when slowly turning their head through the centered view. It applies the expression-fitting change that improved center crossings in DCS with OpenTrack.

## Run the launcher

Use 64-bit Windows with .NET Framework 4.8 or later and the Tobii Eye Tracker 5 runtime **1.133.0.30004**. The launcher checks the installed runtime before applying the change.

1. Download [TobiiCenterFix.exe](releases/v1.0.0/TobiiCenterFix.exe) or extract the [release ZIP](releases/v1.0.0/TobiiCenterFix.zip). The EXE is the only file you need.
2. Double-click the EXE and approve the Windows administrator prompt. The launcher applies the fix automatically and displays **Center fix is active** after it verifies the running service.
3. Use OpenTrack and DCS as usual. You can launch the fix while both are running. Switching runtimes briefly interrupts tracking.

Closing the window leaves the fix active. Click **Disable fix** to restore stock tracking. Restarting Windows or the Tobii service also restores stock tracking. Reopen the launcher to reapply the fix.

## How it works

The launcher makes a private copy of the installed runtime in Program Files, disables 19 expression-fitting flags in that copy, and verifies its SHA-256 hash against the tested build. It starts the Tobii service from the verified copy, then points the next service start back to the installed runtime. The window checks the running service every three seconds.

Use `TobiiCenterFix.exe /check` for a read-only compatibility check or `TobiiCenterFix.exe /restore` to return to stock tracking from the command line. This is an unsigned community tool independent of Tobii.

## Build from source

Run the following in PowerShell from the repository root on 64-bit Windows with .NET Framework 4.8 or later.

```powershell
.\Build.ps1
```

The script compiles the C# source and embedded Windows manifest from `src/` using the .NET Framework compiler. It writes the standalone EXE and a ZIP containing that EXE to `build/`. Versioned release binaries live in `releases/`.
