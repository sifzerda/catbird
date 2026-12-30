# Catbird: Audio Recorder

## Releases

Version 0.1.1 is available for [download](https://github.com/sifzerda/shifter/releases/latest)

## Table of Contents

- [Description](#description)
- [Badges](#badges)
- [Visuals](#visuals)
- [Installation](#installation)
- [Tech](#tech)
- [Support](#support)
- [Contributing](#contributing)
- [Authors and Acknowledgment](#authors-and-acknowledgment)
- [License](#license)
- [Project Status](#project-status)
- [Tasks](#tasks) 

## Description

Catbird is a downloadable desktop application for audio recording, waveform editing, audio analysis and file conversion. It's designed to perform basic Audacity audio recording and exporting functions without the audio filters or audio manipulation, other than volume dB normalizaton, and amplification and de-amplification. It was designed primarily to handle recording audio from DAW or VST inputs, and can handle multi-hour long recording sessions.

It can also record desktop system audio (e.g. video or sound files), microphones, electronic instruments, and external audio devices.

It uses C# and XAML, and was built with .NET 11, .NETSDK, WPF, Windows SDK frameworks. It uses OOP (Object-oriented programming), MVVM (Model-View-ViewModel) architecture, and state management.

## Badges

[![License](https://img.shields.io/github/license/sifzerda/catbird?color=blue)](https://github.com/sifzerda/catbird/blob/master/LICENSE)

[![Release](https://img.shields.io/github/v/release/sifzerda/catbird)](https://github.com/sifzerda/catbird/releases)
[![Downloads](https://img.shields.io/github/downloads/sifzerda/catbird/total)](https://github.com/sifzerda/catbird/releases) [![Last Commit](https://img.shields.io/github/last-commit/sifzerda/catbird)](https://github.com/sifzerda/catbird/commits/master) [![Repo Size](https://img.shields.io/github/repo-size/sifzerda/catbird)](https://github.com/sifzerda/catbird)

![C#](https://img.shields.io/badge/C%23-239120?style=for-the-badge&logo=csharp&logoColor=white) ![.NET 11](https://img.shields.io/badge/.NET_11-512BD4?style=for-the-badge&logo=dotnet&logoColor=white) ![WPF](https://img.shields.io/badge/WPF-0078D4?style=for-the-badge&logo=dotnet&logoColor=white) ![XAML](https://img.shields.io/badge/XAML-0C54C2?style=for-the-badge&logo=xaml&logoColor=white) ![Windows](https://img.shields.io/badge/Windows-0078D6?style=for-the-badge&logo=windows&logoColor=white) ![Visual Studio](https://img.shields.io/badge/Visual_Studio-5C2D91?style=for-the-badge&logo=visualstudio&logoColor=white) ![GitHub](https://img.shields.io/badge/GitHub-181717?style=for-the-badge&logo=github&logoColor=white) ![Git](https://img.shields.io/badge/Git-F05032?style=for-the-badge&logo=git&logoColor=white) ![NuGet](https://img.shields.io/badge/NuGet-004880?style=for-the-badge&logo=nuget&logoColor=white) ![MVVM](https://img.shields.io/badge/MVVM-512BD4?style=for-the-badge&logo=dotnet&logoColor=white) ![Material Design](https://img.shields.io/badge/Material_Design-757575?style=for-the-badge&logo=materialdesign&logoColor=white) ![NAudio](https://img.shields.io/badge/NAudio-00897B?style=for-the-badge&logo=dotnet&logoColor=white) ![SkiaSharp](https://img.shields.io/badge/SkiaSharp-4285F4?style=for-the-badge&logo=skia&logoColor=white) ![WASAPI](https://img.shields.io/badge/WASAPI-0078D4?style=for-the-badge&logo=windows&logoColor=white) ![MME](https://img.shields.io/badge/MME-005A9E?style=for-the-badge) ![DirectSound](https://img.shields.io/badge/DirectSound-107C10?style=for-the-badge) ![ASIO](https://img.shields.io/badge/ASIO-E02020?style=for-the-badge&logo=steinberg&logoColor=white) ![FFmpeg](https://img.shields.io/badge/FFmpeg-007808?style=for-the-badge&logo=ffmpeg&logoColor=white) ![FFprobe](https://img.shields.io/badge/FFprobe-007808?style=for-the-badge&logo=ffmpeg&logoColor=white) ![JSON](https://img.shields.io/badge/JSON-000000?style=for-the-badge&logo=json&logoColor=white) ![PowerShell](https://img.shields.io/badge/PowerShell-5391FE?style=for-the-badge&logo=powershell&logoColor=white)

## Visuals

![pic1](...)
![pic2](...)
![pic4](...)

### Features:

1. System audio recording: record any audio playing through Windows

2. Supported Audio systems:
- Windows WASAPI
- WASAPI loopback: Capture desktop audio from playback devices;
- Windows MME
- DirectSound
- ASIO
- Stereo Mix: Record through supported sound card Stereo Mix input
- Microphone: Record from a connected microphone
- Line-in: external audio sources
- Electronic instruments playing through VST or DAWs
- Mono and Stereo: single channel and L&R channel recording

3. Multi-hour recording capability
- Supports Multiple recording tabs open simultaneously

4. Pause, resume, undo, redo

5. Live Recording UI Display
- Displays incoming audio in waveform during recording
- Monitors incoming audio levels
- Detects excessive recording dB levels
- Displays elapsed recording time
- Estimates remaining recording time available (based on system memory)
- Monitors available recording storage
- Generates recording file names using configurable time-dated templates for quick unnamed saving
- Zoom in/out of audio timeline
- left right channel displays
- playback cursor
- Viewport-based rendering and window-responsive layout
- Long-recording waveform optimisation

6. Audio Recovery Service:
- Periodically preserves recording metadata
- Handles unexpected recording interruptions/crashes/disconnections
- Recover interrupted recording sessions 

7. Audio selection and editing:
- Select parts of audio
- Amplify or de-amplify parts of audio
- Decrease or increase volume
- Normalization: Adjust peak amplitude to a target dBFS level
= Detect potentially clipped parts of audio
- Undo, Redo
- Cut, Copy, Paste, Delete, Trim highlighted audio
- Select All
- Persistent editing history
- Cross-recording clipboard: copy/cut/paste between recording files

8. Audio Saving and Conversion
- Sample-rate conversion: transfer between different sample rates
- Channel conversion: convert mono to stereo or vice versa
- Playback of edited audio
- Undo or redo editing changes
- Waveform rendering reflects current edits

9. Supported Audio File Formats:
- WAV, MP3, FLAC, AAC, MPEG-4, WMA, OGG, Opus, AIFF
- creates .catbird files to save and resume audio editing changes

10. Exporting:
- Import and Export supported file types
- Selectable bitrates for MP3, AAC, M4A, WMA
- Configurable FLAC compression: 16-bit, or 24-bit
- Configurable WAV compression: 16-bit PCM, 24-bit PCM, 32-bit floating-point
- RF64 support for large WAV files
- Cancel pending imports and exports
- Save export preferences
- Batch audio imports and import queueing
- Audio stream decoding and format inspection

11. Configurable Metronome

## Installation

Download the Windows x64 application ZIP from Releases. Extract the whole folder and run **Catbird.exe**. Keep the DLLs and audio tools alongside the executable. Self-contained builds include the .NET runtime.

```bash
### Install dependencies
dotnet restore

### Run development build
dotnet run --project Catbird.csproj

### Build
dotnet build Catbird.slnx -c Release

### Run automated stress tests
dotnet run --project __tests__/Catbird.StressTests -c Release

### Clean build
dotnet clean Catbird.slnx
dotnet restore Catbird.slnx --force
dotnet build Catbird.slnx --no-incremental

### Check installed packages
dotnet list Catbird.csproj package

### Install FFmpeg and FFprobe
winget install --id Gyan.FFmpeg -e
```

### Record audio playing on your PC

1. Start playback in your browser or program and check which Windows output you hear it through.
2. In Catbird, set **Audio Host** to **Windows WASAPI**.
3. Under **Recording Device**, choose the **(Loopback)** entry for that same output. For example, if you hear the audio through your speakers, choose the speakers' loopback entry.
4. Press **Record**, play a short passage, then press **Stop** and listen back before starting a long session.

Loopback captures other sounds sent to that output too. If your music uses a dedicated ASIO output, it may bypass the Windows mix. Try shared Windows audio or select a loopback input supplied by your interface. For a microphone or line input, choose the input directly.

### Editing and export

- Open a new recording while keeping previous takes available in separate tabs.
- Drag across the waveform to select a passage. Amplify, attenuate, peak-normalise, cut, copy, paste, delete or trim it.
- Undo or redo changes and save a `.catbird` project to continue editing later.
- Export the full recording or just the selected passage as WAV, MP3, FLAC, AAC, M4A or WMA.

WAV export works on its own. Other export formats use FFmpeg. Import uses both FFmpeg and FFprobe. If your build lacks these tools, place `ffmpeg.exe`, `ffprobe.exe` and their required DLLs beside `Catbird.exe`, then restart Catbird.

### Long recording sessions

Two hours of stereo audio at 48 kHz in 32-bit float takes about **2.57 GiB** of raw audio storage. Leave extra room for other takes, project files and exports. Save important recordings before clearing temporary storage.

## Tech

- [C#](https://learn.microsoft.com/en-us/dotnet/csharp/): Primary language used
- [.NET 11](https://dotnet.microsoft.com/): App development framework
- [WPF](https://learn.microsoft.com/en-us/dotnet/desktop/wpf/): Windows desktop application framework
- [Windows Desktop SDK](https://learn.microsoft.com/en-us/windows/apps/windows-app-sdk/)
- [.NET SDK](https://dotnet.microsoft.com/en-us/download): Compilation and publishing
- [XAML](https://learn.microsoft.com/en-us/dotnet/desktop/wpf/xaml/)
- [CommunityToolkit.Mvvm](https://github.com/CommunityToolkit/dotnet)
- [Material Design in XAML](https://github.com/MaterialDesignInXAML/MaterialDesignInXamlToolkit)
- [NAudio](https://github.com/naudio/NAudio) and [NAudio.Asio](https://www.nuget.org/packages/NAudio.Asio): Audio recording and playback, including for ASIO
- [SkiaSharp](https://github.com/mono/SkiaSharp) and [SkiaSharp.Views.WPF](https://www.nuget.org/packages/SkiaSharp.Views.WPF): Waveform rendering
- [Windows WASAPI](https://learn.microsoft.com/en-us/windows/win32/coreaudio/wasapi)
- [Windows MME](https://learn.microsoft.com/en-us/windows/win32/multimedia/windows-multimedia)
- [DirectSound](https://learn.microsoft.com/en-us/previous-versions/windows/desktop/ee416960(v=vs.85))
- [ASIO](https://www.steinberg.net/developers/)
- [FFmpeg](https://ffmpeg.org/) and [FFprobe](https://ffmpeg.org/ffprobe.html): audio file and metadata inspection and encoding
- [System.Text.Json](https://learn.microsoft.com/en-us/dotnet/standard/serialization/system-text-json/)
- [MSBuild](https://github.com/dotnet/msbuild)
- [PowerShell](https://github.com/PowerShell/PowerShell)

## Support

For support, users can contact me through my portfolio contact form: [here](https://next-portfolio-sifzerdas-projects.vercel.app/contact)

## Contributing

Any contributions you make are greatly appreciated.

If you have a suggestion that would make this better, please fork the repo and create a pull request. You can also simply open an issue with the tag "enhancement". 
1.	Fork the Project
2.	Create your Feature Branch (git checkout -b feature/NewFeature)
3.	Commit your Changes (git commit -m 'Add some NewFeature')
4.	Push to the Branch (git push origin feature/NewFeature)
5.	Open a Pull Request

## Authors and Acknowledgment

The author acknowledges and credits those who have contributed to this project, including:

- [FFmpeg](https://ffmpeg.org/)
- [FFprobe](https://ffmpeg.org/)

## License

Distributed under the Apache 2.0 License. See LICENSE.txt for more information. See [LICENSE](LICENSE) for Catbird's licence. Third-party software, including [FFmpeg](https://ffmpeg.org/), retains its own licences.


## Project Status

This project is complete. 












CATBIRD README





Features:

Immediate playback functionality: Immediate Audio playback of recorded audio.




Extras:

Loop playback: Highlight a part of recorded audio and play on a loop.

Unsaved recording service: 5 sec updating during recording; audio recovery stages on accidental shutdown/crash/tech input (aux connection, bluetooth de-sync, etc) loss. 

Loop playback: Highlight a part of recorded audio and play on a loop.

Waveform Canvas: Waveforms of audio rendered while recording


 




- Highlight a part of recorded audio and play selectively
3. Loop playback: have a highlighted part of the recording play on a loop
Cut, Copy, Paste and Delete

ID	Feature	Difficulty
1A	Amplify or de-amplify selected audio	
1B	Normalise recording to a target dB level
1C	Cut, copy, paste and delete
1D	Trim everything outside a selection
1G	Undo and redo history
2A	Export WAV
2B	Export MP3 with selectable bitrate
2C	Export FLAC
2D	Export AAC, M4A and WMA
2E	Export only selected audio
2F	Import existing audio files
3G	Remaining recording time and disk space display
3I	ASIO recording support
3K	DirectSound recording support
3L	Automatic recording naming templates
4A	MME playback support
4B	Live playback level meters
7B	Metronome with configurable tempo
8B	Custom Catbird application icon and branding

8C	Custom window title bar
8J	Preferences window

8K	Replace standard Windows message boxes with themed dialogs
8L	Recent recordings and projects menu
8O	Responsive layout for smaller windows
ID	Feature	 
9A	Full codebase review and refactoring	 
9B	Reduce memory usage and allocations	 
9C	Improve waveform rendering performance	 
9D	Optimise startup time	 
9E	Structured logging and error reports	 
9F	Configurable recording storage directory	 
9G	Temporary recording storage management	 
9H	Automatic project backups	 
9I	Prevent multiple Catbird instances	 
9J	Expand automated regression testing	 
9K	GitHub Actions automated builds and tests	 
9L	Long-duration real-time recording validation	

ID	Feature	Difficulty
10A	Standalone Windows executable	 
10B	Windows installer	 
10C	Portable application version	 
10D	GitHub Releases integration	 
10E	Automatic update checking	 
10F	About Catbird window	 
10G	.catbird project file association	 
10H	Application version management	

 
Standalone Windows executable
Portable application version
Windows installer
Pre-record/setup/initialization features:
-	Sound software support: WASAPI, MME, DIRECTSOUN D, ASIO recording support ETC

Record features:
Line-in, stereo, speakers, etc
-	Displays remaining recording time, available disk space
-	Automatic recording naming templates (for unnamed saved files)
-	ASIO
-	Built-in synchronized metronome, tempo time signature and accent controls
Post-record Audio Editing:
-	Undo and redo functions
-	- Peak normalisation to a target dB level
-	
-	Amplify and de-amplify
-	 Copy/cut/paste audio
-	Trim selected audio regions
-	Export audio formats: WAV, MP3, FLAC, AAC, M4A, WMA
-	Import existing audio
-	-recent projects display
- Temporary recording storage management
- unsaved recording recovery system
- .catbird project file association

CSS: responsive layout
