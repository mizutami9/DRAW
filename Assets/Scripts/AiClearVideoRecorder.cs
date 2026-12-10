#if NICO_DRAW_AI_TEST
using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Threading;
using UnityEngine;
using UnityEngine.Rendering;
using Debug = UnityEngine.Debug;

namespace DrawBody.Prototype
{
    public sealed class AiClearVideoRecorder : MonoBehaviour
    {
        private const int FramesPerSecond = 30;
        private const int BufferCount = 4;

        private readonly ConcurrentQueue<byte[]> available = new ConcurrentQueue<byte[]>();
        private readonly BlockingCollection<VideoFrame> frames = new BlockingCollection<VideoFrame>(BufferCount);
        private readonly ConcurrentQueue<byte[]> audioAvailable = new ConcurrentQueue<byte[]>();
        private readonly ConcurrentQueue<AudioBlock> audioBlocks = new ConcurrentQueue<AudioBlock>();
        private readonly object audioGate = new object();
        private AudioSource[] bgmSources;
        private bool[] bgmMuteStates;
        private AudioListener audioListener;
        private AiClearAudioTap audioTap;
        private bool captureAudio;
        private bool silentVideo;
        private int audioSampleRate;
        private double audioOrigin;
        private long firstAudioFrame = long.MinValue;
        private int audioChannels;
        private long audioFrames;
        private long nonzeroSamples;
        private long droppedAudioBlocks;
        private readonly byte[] silence = new byte[8192];
        private RenderTexture captureTexture;
        private string outputPath;
        private string encoderPath;
        private string stageId;
        private int width;
        private int height;
        private int endFrame;
        private string captureError;
        private volatile bool writerExited;
        private volatile bool stopRequested;
        private bool writerStarted;
        private AsyncGPUReadbackRequest readback;
        private bool readbackPending;

        private readonly struct VideoFrame
        {
            public readonly int index;
            public readonly byte[] pixels;

            public VideoFrame(int index, byte[] pixels)
            {
                this.index = index;
                this.pixels = pixels;
            }
        }

        private readonly struct AudioBlock
        {
            public readonly byte[] bytes;
            public readonly int channels;
            public readonly int samples;
            public readonly long startFrame;

            public AudioBlock(byte[] bytes, int channels, int samples, long startFrame)
            {
                this.bytes = bytes;
                this.channels = channels;
                this.samples = samples;
                this.startFrame = startFrame;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
#if UNITY_EDITOR || NICO_DRAW_AI_TEST
            string[] arguments = Environment.GetCommandLineArgs();
            string output = ReadArgument(arguments, "-pico-ai-video-file");
            string encoder = ReadArgument(arguments, "-pico-ai-video-ffmpeg");
            if (string.IsNullOrWhiteSpace(output) || string.IsNullOrWhiteSpace(encoder)) return;

            var root = new GameObject("NICO DRAW AI Video Recorder");
            DontDestroyOnLoad(root);
            var recorder = root.AddComponent<AiClearVideoRecorder>();
            recorder.outputPath = output;
            recorder.encoderPath = encoder;
            recorder.stageId = ReadArgument(arguments, "-pico-regression-stage");
            recorder.silentVideo = Array.IndexOf(arguments, "-pico-ai-video-silent") >= 0;
#endif
        }

        private IEnumerator Start()
        {
            yield return new WaitForSecondsRealtime(2f);
            var endOfFrame = new WaitForEndOfFrame();
            yield return endOfFrame;

            try
            {
                BeginRecording();
            }
            catch (Exception exception)
            {
                string message = exception.Message;
                ThreadPool.QueueUserWorkItem(_ => ReportError(message));
                Destroy(gameObject);
                yield break;
            }

            StageManager stage = null;
            double beganAt = Time.realtimeSinceStartupAsDouble;
            lock (audioGate)
            {
                audioOrigin = AudioSettings.dspTime;
                captureAudio = !silentVideo;
            }
            double stopAt = double.PositiveInfinity;
            int requestedFrame = -1;
            while (!writerExited)
            {
                double now = Time.realtimeSinceStartupAsDouble;
                if (double.IsPositiveInfinity(stopAt))
                {
                    if (stage == null) stage = FindFirstObjectByType<StageManager>();
                    if (IsRecordedStageCleared(stage)) stopAt = now + 4;
                }
                if (stopRequested) stopAt = Math.Min(stopAt, now);
                if (now >= stopAt && captureAudio)
                    lock (audioGate) captureAudio = false;

                try
                {
                    if (readbackPending && readback.done)
                    {
                        readbackPending = false;
                        if (!readback.hasError && available.TryDequeue(out byte[] pixels))
                        {
                            readback.GetData<byte>().CopyTo(pixels);
                            if (!frames.TryAdd(new VideoFrame(requestedFrame, pixels)))
                                available.Enqueue(pixels);
                        }
                    }

                    if (now < stopAt)
                    {
                        int index = (int)((now - beganAt) * FramesPerSecond);
                        if (!readbackPending && index > requestedFrame && !available.IsEmpty
                            && Screen.width == width && Screen.height == height)
                        {
                            ScreenCapture.CaptureScreenshotIntoRenderTexture(captureTexture);
                            readback = AsyncGPUReadback.Request(captureTexture, 0, TextureFormat.RGBA32);
                            readbackPending = true;
                            requestedFrame = index;
                        }
                    }
                }
                catch (Exception exception)
                {
                    captureError = exception.Message;
                    break;
                }

                if (now >= stopAt && !readbackPending)
                {
                    endFrame = (int)Math.Ceiling((stopAt - beganAt) * FramesPerSecond);
                    break;
                }
                yield return endOfFrame;
            }

            CompleteRecording();
            while (readbackPending && !readback.done)
                yield return endOfFrame;
            readbackPending = false;
            Destroy(gameObject);
        }

        private void LateUpdate()
        {
            if (bgmSources == null)
            {
                GameBgm bgm = FindFirstObjectByType<GameBgm>();
                if (bgm != null)
                {
                    bgmSources = bgm.GetComponentsInChildren<AudioSource>(true);
                    bgmMuteStates = new bool[bgmSources.Length];
                    for (int i = 0; i < bgmSources.Length; i++)
                        bgmMuteStates[i] = bgmSources[i].mute;
                }
            }
            if (bgmSources != null)
                foreach (AudioSource source in bgmSources)
                    if (source != null) source.mute = true;

            if (silentVideo || !writerStarted || writerExited || (audioListener != null && audioListener.isActiveAndEnabled))
                return;
            if (audioTap != null) Destroy(audioTap);
            audioListener = null;
            foreach (AudioListener listener in FindObjectsByType<AudioListener>(FindObjectsSortMode.None))
            {
                if (!listener.isActiveAndEnabled) continue;
                audioListener = listener;
                audioTap = listener.gameObject.AddComponent<AiClearAudioTap>();
                audioTap.recorder = this;
                break;
            }
        }

        internal void CaptureAudio(float[] samples, int channels, double dspTime)
        {
            lock (audioGate)
            {
                if (!captureAudio || channels <= 0) return;
                if (!audioAvailable.TryDequeue(out byte[] bytes))
                {
                    droppedAudioBlocks++;
                    return;
                }
                int length = samples.Length * sizeof(float);
                if (length > bytes.Length)
                {
                    droppedAudioBlocks++;
                    audioAvailable.Enqueue(bytes);
                    return;
                }
                Buffer.BlockCopy(samples, 0, bytes, 0, length);
                long start = (long)Math.Round((dspTime - audioOrigin) * audioSampleRate);
                audioBlocks.Enqueue(new AudioBlock(bytes, channels, samples.Length, start));
            }
        }

        private bool IsRecordedStageCleared(StageManager stage)
        {
            if (stage == null || !stage.IsStageCleared) return false;
            if (!string.IsNullOrEmpty(stageId)) return stage.CurrentStageId == stageId;
            return stage.CurrentStageId != "title" && stage.CurrentStageId != "1-0";
        }

        private void BeginRecording()
        {
            if (!SystemInfo.supportsAsyncGPUReadback)
                throw new InvalidOperationException("Async GPU readback is unavailable.");

            width = Screen.width;
            height = Screen.height;
            if (width < 2 || height < 2)
                throw new InvalidOperationException("The game window is too small to record.");

            captureTexture = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32);
            if (!captureTexture.Create())
                throw new InvalidOperationException("Could not create the video capture texture.");
            for (int i = 0; i < BufferCount; i++)
                available.Enqueue(new byte[checked(width * height * 4)]);
            audioSampleRate = AudioSettings.outputSampleRate;
            AudioSettings.GetDSPBufferSize(out int audioBufferLength, out _);
            if (audioSampleRate <= 0 || audioBufferLength <= 0)
                throw new InvalidOperationException("The game audio output is unavailable.");
            for (int i = 0; i < 128; i++)
                audioAvailable.Enqueue(new byte[checked(audioBufferLength * 8 * sizeof(float))]);

            new Thread(WriteVideo) { IsBackground = true, Name = "AI video encoder" }.Start();
            writerStarted = true;
        }

        private void WriteVideo()
        {
            try
            {
                string fullPath = Path.GetFullPath(outputPath);
                Directory.CreateDirectory(Path.GetDirectoryName(fullPath));
                File.Delete(fullPath + ".done");
                File.Delete(fullPath + ".error");
                string videoPath = fullPath + ".video.mp4";
                string audioPath = fullPath + ".audio.f32";
                var startInfo = new ProcessStartInfo
                {
                    FileName = encoderPath,
                    Arguments = $"-hide_banner -loglevel error -y -f rawvideo -pixel_format rgba " +
                        $"-video_size {width}x{height} -framerate {FramesPerSecond} -i pipe:0 " +
                        "-vf crop=trunc(iw/2)*2:trunc(ih/2)*2 -an -c:v libx264 -preset veryfast " +
                        "-threads 2 -crf 18 -pix_fmt yuv420p -f mp4 " + QuoteArgument(videoPath),
                    UseShellExecute = false,
                    RedirectStandardInput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true
                };

                using (var audio = File.Create(audioPath))
                using (Process encoder = Process.Start(startInfo))
                {
                    var errors = encoder.StandardError.ReadToEndAsync();
                    int written = 0;
                    byte[] previous = null;
                    var stopCheck = Stopwatch.StartNew();
                    using (Stream input = encoder.StandardInput.BaseStream)
                    {
                        while (!frames.IsCompleted)
                        {
                            DrainAudio(audio);
                            if (!stopRequested && stopCheck.ElapsedMilliseconds >= 250)
                            {
                                stopRequested = File.Exists(fullPath + ".stop");
                                stopCheck.Restart();
                            }
                            if (!frames.TryTake(out VideoFrame frame, 20)) continue;
                            while (written < frame.index)
                            {
                                byte[] repeated = previous ?? frame.pixels;
                                input.Write(repeated, 0, repeated.Length);
                                written++;
                            }
                            input.Write(frame.pixels, 0, frame.pixels.Length);
                            written++;
                            if (previous != null) available.Enqueue(previous);
                            previous = frame.pixels;
                        }

                        while (previous != null && written < endFrame)
                        {
                            input.Write(previous, 0, previous.Length);
                            written++;
                        }
                    }

                    DrainAudio(audio);
                    if (!encoder.WaitForExit(30000))
                    {
                        encoder.Kill();
                        throw new IOException("FFmpeg timed out while finalizing the video.");
                    }
                    if (encoder.ExitCode != 0)
                        throw new IOException($"FFmpeg exited with code {encoder.ExitCode}. {errors.GetAwaiter().GetResult()}");
                    if (captureError != null) throw new IOException(captureError);
                    if (written == 0) throw new IOException("No frames were captured.");
                }

                if (silentVideo)
                {
                    File.Move(videoPath, fullPath);
                    File.Delete(audioPath);
                    File.WriteAllText(fullPath + ".done", "{\"bgmMuted\":true,\"audioSource\":\"none\"}");
                    return;
                }
                if (audioChannels == 0 || audioFrames == 0)
                    throw new IOException("No AudioListener samples were captured.");
                MuxAudio(videoPath, audioPath, fullPath);
                File.Delete(videoPath);
                File.Delete(audioPath);
                File.WriteAllText(fullPath + ".done",
                    $"{{\"audioSampleRate\":{audioSampleRate},\"audioChannels\":{audioChannels}," +
                    $"\"audioSamples\":{audioFrames * audioChannels},\"audioNonZeroSamples\":{nonzeroSamples}," +
                    $"\"audioFirstFrameOffset\":{firstAudioFrame},\"audioDroppedBlocks\":{droppedAudioBlocks}," +
                    "\"bgmMuted\":true,\"audioSource\":\"host-audio-listener\"}");
            }
            catch (Exception exception)
            {
                ReportError(exception.Message);
            }
            finally
            {
                writerExited = true;
            }
        }

        private void DrainAudio(Stream audio)
        {
            while (audioBlocks.TryDequeue(out AudioBlock block))
            {
                if (audioChannels == 0)
                {
                    audioChannels = block.channels;
                    firstAudioFrame = block.startFrame;
                }
                if (audioChannels != block.channels)
                    throw new IOException("AudioListener channel count changed during recording.");

                long gapBytes = (block.startFrame - audioFrames) * audioChannels * sizeof(float);
                while (gapBytes > 0)
                {
                    int count = (int)Math.Min(silence.Length, gapBytes);
                    audio.Write(silence, 0, count);
                    gapBytes -= count;
                }
                long skipped = Math.Max(0, audioFrames - block.startFrame) * audioChannels;
                if (skipped < block.samples)
                {
                    int offset = (int)skipped * sizeof(float);
                    int length = block.samples * sizeof(float);
                    audio.Write(block.bytes, offset, length - offset);
                    for (int i = offset; i < length; i += sizeof(float))
                        if (BitConverter.ToSingle(block.bytes, i) != 0f) nonzeroSamples++;
                    audioFrames = block.startFrame + block.samples / audioChannels;
                }
                audioAvailable.Enqueue(block.bytes);
            }
        }

        private void MuxAudio(string video, string audio, string output)
        {
            using (Process muxer = Process.Start(new ProcessStartInfo
            {
                FileName = encoderPath,
                Arguments = "-hide_banner -loglevel error -y -i " + QuoteArgument(video) +
                    $" -f f32le -ar {audioSampleRate} -ac {audioChannels} -i " + QuoteArgument(audio) +
                    " -map 0:v:0 -map 1:a:0 -c:v copy -c:a aac -b:a 192k -af apad -shortest " +
                    "-movflags +faststart -f mp4 " + QuoteArgument(output),
                UseShellExecute = false,
                RedirectStandardError = true,
                CreateNoWindow = true
            }))
            {
                var errors = muxer.StandardError.ReadToEndAsync();
                if (!muxer.WaitForExit(30000))
                {
                    muxer.Kill();
                    throw new IOException("FFmpeg timed out while adding audio to the video.");
                }
                if (muxer.ExitCode != 0)
                    throw new IOException($"FFmpeg audio mux failed. {errors.GetAwaiter().GetResult()}");
            }
        }

        private void CompleteRecording()
        {
            lock (audioGate) captureAudio = false;
            if (writerStarted && !frames.IsAddingCompleted)
                frames.CompleteAdding();
        }

        private void OnDestroy()
        {
            if (writerStarted && !frames.IsAddingCompleted)
                captureError ??= "The recording ended before the stage clear sequence completed.";
            CompleteRecording();
            if (audioTap != null) Destroy(audioTap);
            if (bgmSources != null)
                for (int i = 0; i < bgmSources.Length; i++)
                    if (bgmSources[i] != null) bgmSources[i].mute = bgmMuteStates[i];
            if (captureTexture != null) Destroy(captureTexture);
        }

        private void ReportError(string message)
        {
            Debug.LogError($"[PICO AI VIDEO] {message}");
            try
            {
                string fullPath = Path.GetFullPath(outputPath);
                Directory.CreateDirectory(Path.GetDirectoryName(fullPath));
                File.Delete(fullPath + ".done");
                File.WriteAllText(fullPath + ".error", message);
            }
            catch (Exception exception)
            {
                Debug.LogError($"[PICO AI VIDEO] Could not write error marker. {exception.Message}");
            }
        }

        private static string ReadArgument(string[] arguments, string name)
        {
            string prefix = name + "=";
            for (int i = 0; i < arguments.Length; i++)
            {
                if (arguments[i].StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    return arguments[i].Substring(prefix.Length);
                if (i + 1 < arguments.Length && string.Equals(arguments[i], name, StringComparison.OrdinalIgnoreCase))
                    return arguments[i + 1];
            }
            return null;
        }

        private static string QuoteArgument(string argument)
        {
            // Escape runs of backslashes before a quote and before the closing quote.
            var quoted = new System.Text.StringBuilder().Append('"');
            int backslashes = 0;
            foreach (char character in argument)
            {
                if (character == '\\')
                {
                    backslashes++;
                    continue;
                }
                quoted.Append('\\', character == '"' ? backslashes * 2 + 1 : backslashes);
                quoted.Append(character);
                backslashes = 0;
            }
            return quoted.Append('\\', backslashes * 2).Append('"').ToString();
        }
    }

    internal sealed class AiClearAudioTap : MonoBehaviour
    {
        internal volatile AiClearVideoRecorder recorder;

        private void OnAudioFilterRead(float[] data, int channels)
        {
            recorder?.CaptureAudio(data, channels, AudioSettings.dspTime);
        }
    }
}
#endif
