using Catbird.Models;
using Catbird.Models.Editing;
using Catbird.Services;
using Catbird.Services.Audio;
using Catbird.Services.Audio.Playback;
using Catbird.Services.Audio.Recording;
using System.Diagnostics;
using System.IO;

namespace Catbird.StressTests;

internal static partial class Program
{
    private static int passed;
    private static int failed;

    private static readonly string TestDirectory = Path.Combine(Path.GetTempPath(), "Catbird-StressTests", Guid.NewGuid().ToString("N"));

    private static async Task<int> Main(string[] args)
    {
        if (args.Length == 2 && args[0] == "--catbird-gate-probe" &&
            args[1].StartsWith(@"Local\Catbird.Test.", StringComparison.Ordinal))
        {
            using var probe = new LaunchGate(args[1]);
            return probe.IsPrimary ? 1 : 0;
        }

        bool extended = args.Contains("--extended", StringComparer.OrdinalIgnoreCase);

        Console.Title = "Catbird Recording Stress Tests";

        Console.WriteLine();
        Console.WriteLine("CATBIRD RECORDING STRESS TESTS");
        Console.WriteLine("==============================");
        Console.WriteLine();

        Console.WriteLine($"Temporary directory: {TestDirectory}");
        Console.WriteLine($"Extended tests: {extended}");
        Console.WriteLine();

        Directory.CreateDirectory(TestDirectory);

        var timer = Stopwatch.StartNew();

        try
        {
            Run("Audio format calculations", TestAudioFormat);
            Run("Mono recording", TestMonoRecording);
            Run("Stereo recording", TestStereoRecording);
            Run("Recording level meters", TestLevelMeters);
            Run("Clipping detection", TestClipping);
            Run("Live waveform capacity", TestLiveWaveform);
            Run("Pause and resume", TestPause);
            Run("Continuity monitoring", TestContinuity);
            Run("Recording checkpoints", TestCheckpoints);
            Run("Metadata backup recovery", TestMetadataRecovery);
            Run("Interrupted recording recovery", TestInterruptedRecording);

            await RunAsync("Recording queue ordering", TestQueueOrdering);

            Run("Recording queue overflow", TestQueueOverflow);
            Run("Two-hour waveform simulation", TestTwoHourWaveform);
            Run("Playback range boundaries", TestPlaybackRange);
            Run("Continuous loop playback", TestLoopPlayback);
            Run("Loop playback disabled", TestLoopDisabled);

            RunEditingTests();
            RunEditingPlaybackTests();
            RunPersistenceTests();
            RunGainTests();
            RunNormaliseTests();
            RunClipboardTests();
            RunTransferTests();
            RunTrimTests();
            RunOverviewTests();
            RunWavTests();
            RunMp3Tests();
            RunFlacTests();
            RunCompressedExportTests();
            RunExportPreferenceTests();
            RunAudioImportTests();
            RunBatchImportTests();
            RunRecordingCapacityTests();
            RunRecordingNameTests();
            RunPlaybackMeterTests();
            RunMmePlaybackTests();
            RunDirectSoundTests();
            RunAsioInputTests();
            RunMetronomeTests();
            RunPreferencesTests();
            RunDialogTests();
            RunRecentTests();
            RunLayoutTests();
            RunBufferReuseTests();
            RunViewportColumnTests();
            RunStartupTests();
            RunDiagnosticLogTests();
            RunRecordingFolderTests();
            RunSessionSpaceTests();
            RunProjectBackupTests();
            RunLaunchGateTests();
            RunRegressionMatrix();
            RunSessionRefactorTests();
            RunAudioExtentTests();
            RunStartupRecoveryTests();

            // Editing-aware audio analysis

            Run("Original audio analysis", TestOriginalAudioAnalysis);
            Run("Amplified audio analysis", TestAmplifiedAudioAnalysis);
            Run("Attenuated audio analysis", TestAttenuatedAudioAnalysis);
            Run("Trimmed audio analysis", TestTrimmedAudioAnalysis);
            Run("Edited audio clipping", TestEditedAudioClipping);
            Run("Silent audio analysis", TestSilentAudioAnalysis);

            // Editing-aware waveform generation

            Run("Timeline waveform", TestTimelineWaveform);
            Run("Amplified waveform", TestAmplifiedWaveform);
            Run("Attenuated waveform", TestAttenuatedWaveform);
            Run("Trimmed waveform", TestTrimmedWaveform);
            Run("Partial gain waveform", TestPartialGainWaveform);
            Run("Reordered waveform", TestReorderedWaveform);
            Run("Empty timeline waveform", TestEmptyTimelineWaveform);
            Run("Timeline waveform cancellation", TestTimelineWaveformCancellation);

            if (extended)
            {
                Run("Two-hour physical recording", TestTwoHourRecording);
            }

            timer.Stop();

            Console.WriteLine();
            Console.WriteLine("==============================");
            Console.WriteLine($"Passed: {passed}");
            Console.WriteLine($"Failed: {failed}");
            Console.WriteLine($"Elapsed: {timer.Elapsed.TotalSeconds:F2} seconds");
            Console.WriteLine("==============================");
            Console.WriteLine();

            return failed == 0 ? 0 : 1;
        }
        finally
        {
            Cleanup();
        }
    }

    // Test runner

    private static void Run(string name, Action test)
    {
        try
        {
            var timer = Stopwatch.StartNew();

            test();

            timer.Stop();

            passed++;

            Console.ForegroundColor = ConsoleColor.Green;
            Console.WriteLine($"[PASS] {name} ({timer.Elapsed.TotalMilliseconds:F1} ms)");
        }
        catch (Exception ex)
        {
            failed++;

            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine($"[FAIL] {name}");
            Console.WriteLine($"       {ex.Message}");
        }
        finally
        {
            Console.ResetColor();
        }
    }

    private static async Task RunAsync(string name, Func<Task> test)
    {
        try
        {
            var timer = Stopwatch.StartNew();

            await test();

            timer.Stop();

            passed++;

            Console.ForegroundColor = ConsoleColor.Green;
            Console.WriteLine($"[PASS] {name} ({timer.Elapsed.TotalMilliseconds:F1} ms)");
        }
        catch (Exception ex)
        {
            failed++;

            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine($"[FAIL] {name}");
            Console.WriteLine($"       {ex.Message}");
        }
        finally
        {
            Console.ResetColor();
        }
    }

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }

    // Audio format calculations

    private static void TestAudioFormat()
    {
        var format = new AudioFormat(48000, 2);

        Check(format.BytesPerFrame == 8, "Stereo frame size should be 8 bytes.");
        Check(format.BytesPerSecond == 384000, "Incorrect stereo data rate.");

        long bytes = format.GetRequiredStorage(TimeSpan.FromHours(2));

        Check(bytes == 2764800000L, "Incorrect two-hour storage calculation.");

        long frames = format.GetFramesFromBytes(bytes);

        Check(frames == 345600000L, "Incorrect two-hour frame count.");
        Check(format.GetDuration(frames) == TimeSpan.FromHours(2), "Incorrect recording duration.");
    }

    // Mono audio recording

    private static void TestMonoRecording()
    {
        string path = Path.Combine(TestDirectory, "mono.pcm");

        var format = new AudioFormat(48000, 1);

        using (var writer = new AudioFileWriter(path, format))
        {
            float[] samples = new float[48000];

            Array.Fill(samples, 0.25f);

            writer.Write(samples);

            Check(writer.FramesWritten == 48000, "Incorrect mono frame count.");
        }

        Check(new FileInfo(path).Length == 192000, "Incorrect mono file size.");
    }

    // Stereo audio recording and channel separation

    private static void TestStereoRecording()
    {
        string path = Path.Combine(TestDirectory, "stereo.pcm");

        var format = new AudioFormat(48000, 2);
        var processor = new RecordingSampleProcessor();

        processor.Reset(48000);

        using (var writer = new AudioFileWriter(path, format))
        {
            float[] samples = new float[96000];

            for (int i = 0; i < samples.Length; i += 2)
            {
                samples[i] = 0.25f;
                samples[i + 1] = -0.75f;
            }

            processor.Process(samples, writer);

            Check(processor.FramesRecorded == 48000, "Incorrect stereo frame count.");

            var levels = processor.LevelMeter.Read();

            Check(levels.Left == 0.25f, "Incorrect left channel peak.");
            Check(levels.Right == 0.75f, "Incorrect right channel peak.");
        }

        Check(new FileInfo(path).Length == 384000, "Incorrect stereo file size.");

        using var reader = new BinaryReader(File.OpenRead(path));

        Check(reader.ReadSingle() == 0.25f, "Left sample was modified.");
        Check(reader.ReadSingle() == -0.75f, "Right sample was modified.");
    }

    // Meter calculations

    private static void TestLevelMeters()
    {
        var meter = new AudioLevelMeterService();

        meter.Update(0.25f, 0.50f);
        meter.Update(0.75f, 0.20f);

        var levels = meter.Read();

        Check(levels.Left == 0.75f, "Left peak accumulation failed.");
        Check(levels.Right == 0.50f, "Right peak accumulation failed.");

        double db = AudioLevelMeterService.ToDecibels(0.5f);

        Check(Math.Abs(db + 6.0206) < 0.01, "Decibel calculation failed.");

        var reset = meter.Read();

        Check(reset.Left == 0 && reset.Right == 0, "Meter peaks were not cleared.");
    }

    // Full-scale clipping indicators

    private static void TestClipping()
    {
        var meter = new AudioLevelMeterService();

        meter.Update(1.1f, 0.5f);

        var first = meter.Read();

        Check(first.LeftClip, "Left clipping was not detected.");
        Check(!first.RightClip, "False right clipping detection.");

        var second = meter.Read();

        Check(second.LeftClip, "Clipping indicator was not retained.");

        meter.Reset();

        Check(!meter.Read().LeftClip, "Clipping indicator did not reset.");
    }

    // Circular waveform buffer

    private static void TestLiveWaveform()
    {
        var waveform = new LiveWaveformBuffer();

        waveform.Reset(48000);

        float[] samples = new float[96000];

        for (int i = 0; i < samples.Length; i += 2)
        {
            samples[i] = 0.5f;
            samples[i + 1] = -0.25f;
        }

        for (int i = 0; i < 20; i++)
            waveform.Process(samples, 2);

        var peaks = new LivePeak[LiveWaveformBuffer.Capacity];
        int count = waveform.CopyTo(peaks, out double duration);

        Check(count == LiveWaveformBuffer.Capacity, "Waveform capacity exceeded or incomplete.");
        Check(Math.Abs(duration - 20) < 0.001, "Incorrect live waveform duration.");
        Check(peaks[0].LeftMaximum == 0.5f, "Incorrect left waveform peak.");
        Check(peaks[0].RightMinimum == -0.25f, "Incorrect right waveform peak.");
    }

    // Pause controller

    private static void TestPause()
    {
        var controller = new RecordingPauseController();

        Check(!controller.IsPaused, "Recording should initially be active.");

        controller.Pause();

        Check(controller.IsPaused, "Pause failed.");

        controller.Resume();

        Check(!controller.IsPaused, "Resume failed.");

        controller.Pause();
        controller.Reset();

        Check(!controller.IsPaused, "Pause reset failed.");
    }

    // Device timing discontinuities

    private static void TestContinuity()
    {
        var monitor = new RecordingContinuityMonitor();

        monitor.Inspect(0, 480, false, false);
        monitor.Inspect(480, 480, false, false);

        Check(monitor.Discontinuities == 0, "False discontinuity detected.");

        monitor.Inspect(1440, 480, true, false);

        Check(monitor.Discontinuities == 1, "Missing discontinuity.");
        Check(monitor.EstimatedMissingFrames == 480, "Incorrect missing frame estimate.");

        monitor.ResetPosition();
        monitor.Inspect(100000, 480, false, false);

        Check(monitor.Discontinuities == 1, "Pause incorrectly triggered a discontinuity.");
        monitor.Inspect(100480, 480, false, true);
        Check(monitor.TimestampErrors == 1, "Timestamp error detection failed.");
    }

    // Recording checkpoints

    private static void TestCheckpoints()
    {
        string path = Path.Combine(TestDirectory, "checkpoint.pcm");

        var format = new AudioFormat(48000, 2);

        using var writer = new AudioFileWriter(path, format);

        writer.Write(new float[96000]);
        writer.Flush(true);

        Check(writer.CheckpointFrames == 48000, "Incorrect checkpoint frame count.");
        Check(writer.CheckpointCount >= 1, "Checkpoint was not registered.");

        writer.Write(new float[96000]);
        writer.Flush(true);

        Check(writer.CheckpointFrames == 96000, "Second checkpoint failed.");
    }

    // Recover corrupted primary metadata

    private static void TestMetadataRecovery()
    {
        var metadata = new RecordingSessionMetadata
        {
            Name = "Metadata Recovery Test",
            SampleRate = 48000,
            Channels = 2,
            BitsPerSample = 32
        };

        string directory = Path.Combine(TestDirectory, metadata.Id.ToString("N"));

        Directory.CreateDirectory(directory);

        var session = new RecordingSession(metadata, directory);
        var service = new SessionMetadataService();

        service.Save(session);

        Check(File.Exists(session.MetadataPath + ".bak"), "Metadata backup was not created.");

        File.WriteAllText(session.MetadataPath, "{invalid");

        var recovered = service.Load(directory, out string? message);

        Check(recovered.Id == metadata.Id, "Recovered metadata has an incorrect ID.");
        Check(message != null, "Metadata recovery was not reported.");
    }

    // Recover an interrupted recording with outdated metadata

    private static void TestInterruptedRecording()
    {
        var metadata = new RecordingSessionMetadata
        {
            Name = "Interrupted Recording Test",
            SampleRate = 48000,
            Channels = 2,
            BitsPerSample = 32,
            FrameCount = 48000,
            WasRecording = true,
            HasUnsavedChanges = true
        };

        string directory = Path.Combine(TestDirectory, metadata.Id.ToString("N"));

        Directory.CreateDirectory(directory);

        var session = new RecordingSession(metadata, directory);
        var format = new AudioFormat(48000, 2);

        using (var writer = new AudioFileWriter(session.AudioPath, format))
        {
            writer.Write(new float[96000 * 3]);
        }

        var recovery = new RecordingRecoveryService();
        var result = recovery.Inspect(session);

        Check(result?.Recovered == true, "Interrupted recording was not recovered.");
        Check(session.FrameCount == 144000, "Recovery did not restore the actual frame count.");
        Check(!session.RequiresRecovery, "Recovered recording still requires attention.");
        Check(session.HasUnsavedChanges, "Recovered recording lost its unsaved state.");
    }

    // Recording queue ordering and valid buffer lengths

    private static async Task TestQueueOrdering()
    {
        var queue = new RecordingBufferQueue();

        try
        {
            for (int i = 0; i < 100; i++)
            {
                byte[] data = BitConverter.GetBytes(i);

                Check(queue.TryEnqueue(data), "Unexpected queue overflow.");
            }

            queue.Complete();

            int expected = 0;

            await foreach (var buffer in queue.ReadAllAsync())
            {
                try
                {
                    Check(buffer.Length == sizeof(int), "Incorrect valid buffer length.");

                    int value = BitConverter.ToInt32(buffer.Data, 0);

                    Check(value == expected, "Recording queue ordering failed.");

                    expected++;
                }
                finally
                {
                    buffer.Release();
                }
            }

            Check(expected == 100, "Recording buffers were lost.");
        }
        finally
        {
            queue.Complete();
            queue.ReleaseRemaining();
        }
    }

    // Recording queue overflow protection

    private static void TestQueueOverflow()
    {
        var queue = new RecordingBufferQueue();

        byte[] data = new byte[256];

        try
        {
            for (int i = 0; i < RecordingBufferQueue.Capacity; i++)
            {
                Check(queue.TryEnqueue(data), "Queue filled prematurely.");
            }

            Check(!queue.TryEnqueue(data), "Full queue unexpectedly accepted another buffer.");
            Check(queue.OverflowCount == 1, "Queue overflow was not registered.");
            Check(queue.QueuedBuffers == RecordingBufferQueue.Capacity, "Queue capacity was exceeded.");
        }
        finally
        {
            queue.Complete();
            queue.ReleaseRemaining();
        }
    }

    // Simulate two hours of stereo waveform processing

    private static void TestTwoHourWaveform()
    {
        const int sampleRate = 48000;
        const int seconds = 7200;

        var waveform = new LiveWaveformBuffer();

        waveform.Reset(sampleRate);

        float[] block = new float[sampleRate * 2];

        for (int i = 0; i < block.Length; i += 2)
        {
            block[i] = 0.25f;
            block[i + 1] = -0.50f;
        }

        long allocatedBefore = GC.GetAllocatedBytesForCurrentThread();

        var timer = Stopwatch.StartNew();

        for (int i = 0; i < seconds; i++) waveform.Process(block, 2);

        timer.Stop();

        long allocatedAfter = GC.GetAllocatedBytesForCurrentThread();

        var peaks = new LivePeak[LiveWaveformBuffer.Capacity];

        int count = waveform.CopyTo(peaks, out double duration);

        Check(count == LiveWaveformBuffer.Capacity, "Waveform buffer exceeded its fixed capacity.");
        Check(Math.Abs(duration - seconds) < 0.001, "Two-hour waveform duration is incorrect.");

        Console.WriteLine($"       Simulated duration: {duration / 3600:F1} hours");
        Console.WriteLine($"       Processing time: {timer.Elapsed.TotalSeconds:F2} seconds");
        Console.WriteLine($"       Managed allocations: {allocatedAfter - allocatedBefore:N0} bytes");
        Console.WriteLine($"       Retained preview peaks: {count:N0}");
    }

    // Optional full two-hour recording file test

    private static void TestTwoHourRecording()
    {
        const int sampleRate = 48000;
        const int seconds = 7200;

        string path = Path.Combine(TestDirectory, "two-hour-recording.pcm");

        var format = new AudioFormat(sampleRate, 2);

        long required = format.GetRequiredStorage(TimeSpan.FromSeconds(seconds));

        string root = Path.GetPathRoot(TestDirectory) ?? throw new IOException("Unable to identify test drive.");

        var drive = new DriveInfo(root);

        const long reserve = 1024L * 1024 * 1024;

        Check(drive.AvailableFreeSpace >= required + reserve, "Insufficient free disk space for extended test.");

        var processor = new RecordingSampleProcessor();

        processor.Reset(sampleRate);

        float[] samples = new float[sampleRate * 2];

        Array.Fill(samples, 0.25f);

        var timer = Stopwatch.StartNew();

        using (var writer = new AudioFileWriter(path, format))
        {
            for (int i = 0; i < seconds; i++)
            {
                processor.Process(samples, writer);

                if ((i + 1) % 600 == 0)
                {
                    Console.WriteLine($"       Simulated {(i + 1) / 60} of 120 minutes");
                }
            }

            Check(writer.FramesWritten == 345600000L, "Incorrect two-hour writer frame count.");

            writer.Flush(true);

            Check(writer.CheckpointFrames == 345600000L, "Final checkpoint frame count is incorrect.");
        }

        timer.Stop();

        Check(new FileInfo(path).Length == required, "Two-hour recording file size is incorrect.");
        Check(processor.FramesRecorded == 345600000L, "Two-hour processor frame count is incorrect.");

        Console.WriteLine($"       Recording size: {required / 1073741824.0:F2} GiB");
        Console.WriteLine($"       Processing time: {timer.Elapsed.TotalSeconds:F2} seconds");
    }

    // Create a small isolated playback test recording

    private static RecordingSession CreatePlaybackTestSession()
    {
        var metadata = new RecordingSessionMetadata
        {
            Name = "Playback Test",
            SampleRate = 48000,
            Channels = 1,
            BitsPerSample = 32,
            FrameCount = 4
        };

        string directory = Path.Combine(
            TestDirectory, metadata.Id.ToString("N"));

        Directory.CreateDirectory(directory);

        var session = new RecordingSession(metadata, directory);

        var format = new AudioFormat(48000, 1);

        using var writer = new AudioFileWriter(session.AudioPath, format);

        float[] samples = [0.1f, 0.2f, 0.3f, 0.4f];

        writer.Write(samples);

        return session;
    }

    // Verify playback selection boundaries

    private static void TestPlaybackRange()
    {
        var session = CreatePlaybackTestSession();

        using var provider = new SessionWaveProvider(session);

        provider.SetPlaybackRange(1, 3);

        byte[] buffer = new byte[32];

        int bytes = provider.Read(buffer);

        Check(bytes == 8, "Selection should contain two floating-point samples.");
        Check(BitConverter.ToSingle(buffer, 0) == 0.2f, "Incorrect selection start.");
        Check(BitConverter.ToSingle(buffer, 4) == 0.3f, "Incorrect selection end.");
        Check(provider.Read(buffer) == 0, "Playback continued beyond the selected range.");
    }

    // Verify seamless buffer wrapping

    private static void TestLoopPlayback()
    {
        var session = CreatePlaybackTestSession();
        using var provider = new SessionWaveProvider(session);

        provider.SetPlaybackRange(1, 3);
        provider.LoopEnabled = true;

        byte[] buffer = new byte[32];

        int bytes = provider.Read(buffer);

        Check(bytes == 32, "Looping did not fill the playback buffer.");

        for (int i = 0; i < 8; i++)
        {
            float expected = i % 2 == 0 ? 0.2f : 0.3f;
            float actual = BitConverter.ToSingle(buffer, i * 4);

            Check(actual == expected, $"Incorrect loop sample at index {i}.");
        }

        Check(provider.CompletedLoops == 3, "Incorrect completed loop count.");
        Check(provider.SuppliedFrames == 8, "Incorrect supplied frame count.");
    }

    // Verify disabling loop playback

    private static void TestLoopDisabled()
    {
        var session = CreatePlaybackTestSession();

        using var provider = new SessionWaveProvider(session);

        provider.LoopEnabled = true;

        byte[] buffer = new byte[24];

        Check(provider.Read(buffer) == 24, "Initial loop playback failed.");

        provider.LoopEnabled = false;

        int remaining = provider.Read(buffer);

        Check(remaining == 8, "Incorrect remaining audio after disabling looping.");
        Check(provider.Read(buffer) == 0, "Playback continued after looping was disabled.");
    }

    // Remove only files created by this test run

    private static void Cleanup()
    {
        try
        {
            if (Directory.Exists(TestDirectory))
                Directory.Delete(TestDirectory, true);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Could not remove test directory: {ex.Message}");
        }
    }

    // Editing one recording must not affect another

    private static void TestIndependentSessionEditing()
    {
        var first = new SessionEditState(Guid.NewGuid(), 480000, 48000, 2);
        var second = new SessionEditState(Guid.NewGuid(), 480000, 48000, 2);
        var trimmed = first.Timeline.Slice(new AudioEditRange(0, 240000));

        first.ApplyEdit("Trim", trimmed, new AudioEditRange(0, 0), 0);

        Check(first.FrameCount == 240000, "First recording was not edited.");
        Check(second.FrameCount == 480000, "Second recording was unexpectedly modified.");
        Check(first.CanUndo, "First recording should contain undo history.");
        Check(!second.CanUndo, "Undo history leaked into another recording.");
    }

    // Check editing position conversions

    private static void TestSessionEditingTime()
    {
        var state = new SessionEditState(Guid.NewGuid(), 480000, 48000, 2);
        long frame = state.TimeToFrame(TimeSpan.FromSeconds(5));

        Check(frame == 240000, "Time-to-frame conversion failed.");
        Check(state.FrameToTime(frame) == TimeSpan.FromSeconds(5), "Frame-to-time conversion failed.");
        Check(state.TimeToFrame(TimeSpan.FromHours(2)) == 480000, "Frame position exceeded recording duration.");
    }

    // Verify saved revision tracking

    private static void TestSessionSavedRevision()
    {
        var state = new SessionEditState(Guid.NewGuid(), 480000, 48000, 2);
        var trimmed = state.Timeline.Slice(new AudioEditRange(0, 96000));

        state.ApplyEdit("Trim", trimmed, new AudioEditRange(0, 0), 0);

        Check(state.HasUnsavedEdits, "Editing did not create an unsaved revision.");
        state.MarkSaved();

        Check(!state.HasUnsavedEdits, "Saved revision was not recognised.");
        state.Undo();

        Check(state.HasUnsavedEdits, "Undo away from the saved revision should mark changes.");
        state.Redo();

        Check(!state.HasUnsavedEdits, "Redo should restore the saved revision.");
    }

    // Verify original timeline and history retention

    private static void TestSessionHistoryRetention()
    {
        var state = new SessionEditState(Guid.NewGuid(), 345600000L, 48000, 2);
        var range = new AudioEditRange(48000, 96000);
        var trimmed = state.Timeline.Slice(range);

        state.ApplyEdit("Trim", trimmed, new AudioEditRange(0, 0), 0);

        Check(state.OriginalFrameCount == 345600000L, "Original recording length changed.");
        Check(state.FrameCount == 48000, "Edited recording length is incorrect.");
        state.Undo();

        Check(state.FrameCount == 345600000L, "Undo did not restore the two-hour recording.");
        state.ClearHistory();

        Check(!state.CanUndo && !state.CanRedo, "History was not cleared.");
        Check(state.FrameCount == 345600000L, "Clearing history unexpectedly modified audio.");
    }
}
