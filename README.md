# Catbird

Catbird is a Windows audio recorder and waveform editor for recording an electronic drum kit, a microphone or audio playing through your PC. Keep multiple takes open, edit a selection and export it without changing the original recording.

[Download a Windows release](https://github.com/sifzerda/catbird/releases) · [Report an issue](https://github.com/sifzerda/catbird/issues)

## Install

Download the Windows x64 application ZIP from Releases. Extract the whole folder and run **Catbird.exe**. Keep the DLLs and audio tools alongside the executable. Self-contained builds include the .NET runtime.

## Record audio playing on your PC

1. Start playback in your browser or drum software and check which Windows output you hear it through.
2. In Catbird, set **Audio Host** to **Windows WASAPI**.
3. Under **Recording Device**, choose the **(Loopback)** entry for that same output. For example, if you hear the audio through your speakers, choose the speakers' loopback entry.
4. Press **Record**, play a short passage, then press **Stop** and listen back before starting a long session.

Loopback captures other sounds sent to that output too. If your drum software uses a dedicated ASIO output, it may bypass the Windows mix. Try shared Windows audio or select a loopback input supplied by your interface. For a microphone or line input, choose the input directly.

## Editing and export

- Open a new recording while keeping previous takes available in separate tabs.
- Drag across the waveform to select a passage. Amplify, attenuate, peak-normalise, cut, copy, paste, delete or trim it.
- Undo or redo changes and save a `.catbird` project to continue editing later.
- Export the full recording or just the selected passage as WAV, MP3, FLAC, AAC, M4A or WMA.

WAV export works on its own. Other export formats use FFmpeg. Import uses both FFmpeg and FFprobe. If your build lacks these tools, place `ffmpeg.exe`, `ffprobe.exe` and their required DLLs beside `Catbird.exe`, then restart Catbird.

## Long recording sessions

Two hours of stereo audio at 48 kHz in 32-bit float takes about **2.57 GiB** of raw audio storage. Leave extra room for other takes, project files and exports. Save important recordings before clearing temporary storage.

## Build from source

Use Windows x64 and the .NET 11 SDK. For Visual Studio, install the **.NET desktop development** workload. Run these commands from the repository root in PowerShell.

```powershell
dotnet restore .\Catbird.slnx
dotnet build .\Catbird.slnx -c Release -m:1
dotnet run --project .\Catbird.csproj -c Release --no-build
```

### Run the stress tests

Close Catbird first. Make FFmpeg and FFprobe available on PATH for the audio format tests.

```powershell
dotnet run --project .\__tests__\Catbird.StressTests -c Release
```

The test suite covers recording recovery, playback, editing history, waveform generation and audio conversion. For a real recording session, check your particular device and driver with a short test take.

## Licence

See [LICENSE](LICENSE) for Catbird's licence. Third-party software, including [FFmpeg](https://ffmpeg.org/), retains its own licences.
