using Discord;
using Discord.Audio;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace VoiceMessageBroadcastBot.Services
{
    public interface ISimpleAudioService
    {
        Task<IAudioClient> ConnectToVoiceChannel(IVoiceChannel voiceChannel);
        Task PlayAudioAsync(IAudioClient audioClient, string audioFilePath);
        Task PlaySilenceAsync(IAudioClient audioClient, int durationSeconds);
        void StopPlayback();
        Task DisconnectAsync();
        bool IsConnected();
        bool IsPlaying();
        Task JoinChannelAsync(IVoiceChannel channel);
        Task LeaveChannelAsync();
        void EnqueueAudio(byte[] audioData, string description);
        void ClearPlaybackQueue();
        int GetPlaybackQueueCount();
        string GetConnectionStatus();
        IVoiceChannel GetCurrentChannel();
    }

    public class SimpleAudioService : ISimpleAudioService
    {
        private IAudioClient _audioClient;
        private IVoiceChannel _currentChannel;
        private bool _isConnected = false;
        private bool _isPlaying = false;
        private CancellationTokenSource _cancellationTokenSource;
        private readonly object _playbackLock = new object();
        private Queue<byte[]> _audioQueue = new Queue<byte[]>();

        // Для хранения активного аудиоклиента
        private IAudioClient _currentAudioClient;
        private Process _currentFfmpegProcess;

        // Метод из интерфейса - подключается к каналу
        public async Task<IAudioClient> ConnectToVoiceChannel(IVoiceChannel voiceChannel)
        {
            try
            {
                if (_audioClient != null && _isConnected)
                {
                    await LeaveChannelAsync();
                }

                await JoinChannelAsync(voiceChannel);
                _currentAudioClient = _audioClient; // Сохраняем для совместимости
                return _audioClient;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"❌ Ошибка подключения к голосовому каналу: {ex.Message}");
                return null;
            }
        }

        // Ваш существующий метод
        public async Task JoinChannelAsync(IVoiceChannel channel)
        {
            try
            {
                if (!_isConnected)
                {
                    // Добавляем таймаут
                    var connectTask = channel.ConnectAsync();
                    var timeoutTask = Task.Delay(TimeSpan.FromSeconds(30));

                    var completedTask = await Task.WhenAny(connectTask, timeoutTask);

                    if (completedTask == timeoutTask)
                    {
                        throw new TimeoutException("Таймаут подключения к голосовому каналу");
                    }

                    _audioClient = await connectTask;
                    _currentChannel = channel;
                    _isConnected = true;

                    Console.WriteLine($"✅ Подключились к голосовому каналу: {channel.Name}");

                    // Автоматически начинаем режим прослушивания
                    StartPlaybackLoop();
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"❌ Ошибка подключения: {ex.Message}");
                _isConnected = false;
                _audioClient = null;
                throw;
            }
        }

        // Метод из интерфейса - воспроизводит аудиофайл
        public async Task PlayAudioAsync(IAudioClient audioClient, string audioFilePath)
        {
            if (audioClient == null || !File.Exists(audioFilePath))
            {
                Console.WriteLine("❌ Аудиоклиент не найден или файл не существует");
                return;
            }

            try
            {
                Console.WriteLine($"▶️ Начинаю воспроизведение файла: {Path.GetFileName(audioFilePath)}");

                // Создаем FFmpeg процесс для преобразования аудио
                var ffmpeg = CreateStream(audioFilePath);
                _currentFfmpegProcess = ffmpeg;

                using (var output = ffmpeg.StandardOutput.BaseStream)
                {
                    // Читаем данные из FFmpeg
                    var buffer = new byte[3840];
                    int bytesRead;
                    var totalData = new List<byte>();

                    while ((bytesRead = await output.ReadAsync(buffer, 0, buffer.Length)) > 0)
                    {
                        var audioData = new byte[bytesRead];
                        Array.Copy(buffer, audioData, bytesRead);

                        // Добавляем в очередь для воспроизведения
                        EnqueueAudio(audioData, $"часть {totalData.Count + 1}");
                        totalData.AddRange(audioData);
                    }

                    Console.WriteLine($"✅ Файл добавлен в очередь: {Path.GetFileName(audioFilePath)} ({totalData.Count / 1024} KB)");
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"❌ Ошибка воспроизведения аудиофайла: {ex.Message}");
            }
        }

        // Метод из интерфейса - воспроизводит тишину
        public async Task PlaySilenceAsync(IAudioClient audioClient, int durationSeconds)
        {
            if (audioClient == null || !_isConnected)
            {
                Console.WriteLine("❌ Аудиоклиент не найден для тихого потока");
                return;
            }

            try
            {
                Console.WriteLine($"🔇 Запускаю тихий поток на {durationSeconds} секунд");

                // Создаем данные тишины (нулевые байты)
                var silenceBytes = new byte[3840]; // 120ms тишины

                var startTime = DateTime.Now;
                var endTime = startTime.AddSeconds(durationSeconds);

                while (DateTime.Now < endTime && _isConnected)
                {
                    // Добавляем тишину в очередь
                    EnqueueAudio(silenceBytes, "тишина");
                    await Task.Delay(1000); // Отправляем пакет каждую секунду
                }

                Console.WriteLine("✅ Тихий поток завершен");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"❌ Ошибка в тихом потоке: {ex.Message}");
            }
        }

        // Метод из интерфейса - проверка подключения
        public bool IsConnected()
        {
            return _isConnected;
        }

        // Метод из интерфейса - проверка воспроизведения
        public bool IsPlaying()
        {
            lock (_playbackLock)
            {
                return _audioQueue.Count > 0 || _isPlaying;
            }
        }

        // Метод из интерфейса - остановка воспроизведения
        public void StopPlayback()
        {
            StopPlaybackLoop();

            try
            {
                if (_currentFfmpegProcess != null && !_currentFfmpegProcess.HasExited)
                {
                    _currentFfmpegProcess.Kill();
                    Console.WriteLine("⏹️ FFmpeg процесс остановлен");
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"❌ Ошибка остановки FFmpeg: {ex.Message}");
            }
            finally
            {
                _currentFfmpegProcess = null;
            }
        }

        // Метод из интерфейса - отключение
        public async Task DisconnectAsync()
        {
            await LeaveChannelAsync();
        }

        // Ваш существующий метод
        public async Task LeaveChannelAsync()
        {
            StopPlaybackLoop();

            if (_audioClient != null)
            {
                try
                {
                    await _audioClient.StopAsync();
                }
                catch { }
                _audioClient = null;
                _currentAudioClient = null;
            }

            _currentChannel = null;
            _isConnected = false;
            Console.WriteLine("🔇 Отключились от голосового канала");
        }

        // Создать FFmpeg процесс
        private Process CreateStream(string path)
        {
            var ffmpegProcess = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = "ffmpeg",
                    Arguments = $"-hide_banner -loglevel warning -i \"{path}\" -ac 2 -f s16le -ar 48000 pipe:1",
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    CreateNoWindow = true
                }
            };

            ffmpegProcess.Start();
            Console.WriteLine($"🔧 FFmpeg процесс запущен для: {Path.GetFileName(path)}");
            return ffmpegProcess;
        }

        // Ваш существующий метод для добавления аудио в очередь
        public void EnqueueAudio(byte[] audioData, string description)
        {
            lock (_playbackLock)
            {
                _audioQueue.Enqueue(audioData);
                Console.WriteLine($"📥 Добавлено в очередь воспроизведения: {description} ({audioData.Length / 1024} KB)");
                Console.WriteLine($"📊 Размер очереди: {_audioQueue.Count}");
            }
        }

        // Запускаем фоновый цикл воспроизведения
        private void StartPlaybackLoop()
        {
            if (_isPlaying) return;

            _isPlaying = true;
            _cancellationTokenSource = new CancellationTokenSource();

            Task.Run(async () =>
            {
                Console.WriteLine("🔁 Запущен фоновый цикл воспроизведения");

                while (_isPlaying && !_cancellationTokenSource.Token.IsCancellationRequested && _isConnected)
                {
                    try
                    {
                        byte[] nextAudio = null;

                        lock (_playbackLock)
                        {
                            if (_audioQueue.Count > 0)
                            {
                                nextAudio = _audioQueue.Dequeue();
                            }
                        }

                        if (nextAudio != null && _audioClient != null && _isConnected)
                        {
                            await PlayAudioNow(nextAudio);
                        }
                        else
                        {
                            // Нет данных для воспроизведения, ждем
                            await Task.Delay(100);
                        }
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine($"❌ Ошибка в цикле воспроизведения: {ex.Message}");
                        await Task.Delay(1000);
                    }
                }

                Console.WriteLine("⏹️ Фоновый цикл воспроизведения остановлен");
                _isPlaying = false;
            }, _cancellationTokenSource.Token);
        }

        // Остановка фонового цикла
        public void StopPlaybackLoop()
        {
            _isPlaying = false;
            _cancellationTokenSource?.Cancel();

            lock (_playbackLock)
            {
                _audioQueue.Clear();
            }

            Console.WriteLine("⏹️ Остановлен цикл воспроизведения");
        }

        // Непосредственное воспроизведение аудио
        private async Task PlayAudioNow(byte[] audioData)
        {
            if (!_isConnected || _audioClient == null)
                return;

            try
            {
                // Создаем поток для воспроизведения
                using (var audioStream = _audioClient.CreatePCMStream(AudioApplication.Voice, 96000))
                {
                    // Отправляем аудио данные
                    await audioStream.WriteAsync(audioData, 0, audioData.Length);

                    // Завершаем отправку
                    await audioStream.FlushAsync();
                }

                Console.WriteLine($"✅ Воспроизведено аудио ({audioData.Length / 1024} KB)");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"❌ Ошибка воспроизведения: {ex.Message}");
            }
        }

        // Очистка очереди воспроизведения
        public void ClearPlaybackQueue()
        {
            lock (_playbackLock)
            {
                _audioQueue.Clear();
                Console.WriteLine("🗑️ Очередь воспроизведения очищена");
            }
        }

        public string GetConnectionStatus()
        {
            return _isConnected ? $"✅ Подключен к {_currentChannel?.Name}" : "❌ Не подключен";
        }

        public IVoiceChannel GetCurrentChannel()
        {
            return _currentChannel;
        }

        public int GetPlaybackQueueCount()
        {
            lock (_playbackLock)
            {
                return _audioQueue.Count;
            }
        }
    }
}