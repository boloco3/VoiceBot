using Discord;
using Discord.Commands;
using System;
using System.Threading.Tasks;
using VoiceMessageBroadcastBot.Services;
using Discord.Audio;

namespace VoiceMessageBroadcastBot.Commands
{
    public class BasicCommands : ModuleBase<SocketCommandContext>
    {
        private readonly SimpleAudioService _audioService;
        private readonly LocalSpeechService _speechService;
        private readonly AudioQueueService _queueService;

        private bool _keepAliveRunning = false;
        private IAudioClient _currentAudioClient;

        public BasicCommands(
            SimpleAudioService audioService,
            LocalSpeechService speechService,
            AudioQueueService queueService)
        {
            _audioService = audioService;
            _speechService = speechService;
            _queueService = queueService;
        }

        [Command("join")]
        public async Task JoinCommand()
        {
            var user = Context.User as IGuildUser;
            if (user?.VoiceChannel == null)
            {
                await ReplyAsync("🎤 Вы должны быть в голосовом канале!");
                return;
            }

            var voiceChannel = user.VoiceChannel;
            int maxRetries = 3;
            int retryCount = 0;

            while (retryCount < maxRetries)
            {
                try
                {
                    _currentAudioClient = await _audioService.ConnectToVoiceChannel(voiceChannel);

                    if (_currentAudioClient != null)
                    {
                        await ReplyAsync($"✅ Подключился к {voiceChannel.Name}");

                        if (!_keepAliveRunning)
                        {
                            _ = Task.Run(async () =>
                            {
                                _keepAliveRunning = true;
                                Console.WriteLine("🔧 Запущен фоновый поток удержания соединения");

                                while (_audioService.IsConnected())
                                {
                                    await _audioService.PlaySilenceAsync(_currentAudioClient, 300);
                                    await Task.Delay(1000);
                                }

                                _keepAliveRunning = false;
                                Console.WriteLine("🔧 Фоновый поток удержания остановлен");
                            });
                        }
                        return;
                    }
                }
                catch (Exception ex)
                {
                    retryCount++;
                    Console.WriteLine($"⚠️ Попытка {retryCount}/{maxRetries} не удалась: {ex.Message}");

                    if (retryCount < maxRetries)
                    {
                        await ReplyAsync($"⚠️ Попытка подключения {retryCount}/{maxRetries}...");
                        await Task.Delay(2000);
                    }
                }
            }

            await ReplyAsync("❌ Не удалось подключиться к голосовому каналу после нескольких попыток");
        }

        [Command("play")]
        public async Task PlayCommand([Remainder] string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                await ReplyAsync("📝 Укажите текст для озвучки!");
                return;
            }

            var user = Context.User as IGuildUser;
            if (user?.VoiceChannel == null)
            {
                await ReplyAsync("🎤 Вы должны быть в голосовом канале!");
                return;
            }

            if (!_audioService.IsConnected() || _currentAudioClient == null)
            {
                await JoinCommand();
                await Task.Delay(1500);
            }

            var item = _queueService.AddToQueue(
                Context.User.Id.ToString(),
                Context.User.Username,
                text
            );

            await ReplyAsync($"📥 Добавлено в очередь: `{text}`\nПозиция в очереди: {_queueService.GetQueueCount()}");

            if (!_audioService.IsPlaying())
            {
                _ = Task.Run(async () => await ProcessQueueInBackground());
            }
        }

        private async Task ProcessQueueInBackground()
        {
            Console.WriteLine("🔊 Запущен фоновый обработчик очереди");

            while (_queueService.GetQueueCount() > 0 && _audioService.IsConnected())
            {
                var nextItem = _queueService.GetNext();
                if (nextItem != null)
                {
                    Console.WriteLine($"🎵 Обрабатываю: {nextItem.Text}");

                    var audioPath = await _speechService.SynthesizeSpeechAsync(nextItem.Text);

                    if (!string.IsNullOrEmpty(audioPath) && System.IO.File.Exists(audioPath))
                    {
                        Console.WriteLine($"🔊 Файл создан: {audioPath}");

                        try
                        {
                            await _audioService.PlayAudioAsync(_currentAudioClient, audioPath);
                        }
                        catch (Exception ex)
                        {
                            Console.WriteLine($"❌ Ошибка воспроизведения: {ex.Message}");
                        }
                    }
                    else
                    {
                        Console.WriteLine($"❌ Не удалось создать аудиофайл для: {nextItem.Text}");
                    }

                    try
                    {
                        if (System.IO.File.Exists(audioPath))
                        {
                            System.IO.File.Delete(audioPath);
                            Console.WriteLine($"🗑️ Файл удален: {audioPath}");
                        }
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine($"⚠️ Не удалось удалить файл: {ex.Message}");
                    }
                }

                await Task.Delay(1000);
            }

            Console.WriteLine("📭 Очередь пуста или бот отключен");
        }

        [Command("leave")]
        public async Task LeaveCommand()
        {
            if (_audioService.IsConnected())
            {
                await _audioService.DisconnectAsync();
                _currentAudioClient = null;
                _keepAliveRunning = false;
                await ReplyAsync("👋 Отключился от голосового канала");
            }
            else
            {
                await ReplyAsync("🤔 Я и так не подключен к голосовому каналу");
            }
        }

        [Command("queue")]
        public async Task QueueCommand()
        {
            var info = _queueService.GetQueueInfo();
            await ReplyAsync(info);
        }

        [Command("clear")]
        public async Task ClearCommand()
        {
            _queueService.ClearQueue();
            _audioService.StopPlayback();
            await ReplyAsync("🗑️ Очередь очищена и воспроизведение остановлено");
        }

        [Command("ping")]
        public async Task PingCommand()
        {
            await ReplyAsync("🏓 Pong!");
        }

        [Command("status")]
        public async Task StatusCommand()
        {
            var status = $"**Статус бота:**\n" +
                        $"🔗 Подключен: {(_audioService.IsConnected() ? "✅" : "❌")}\n" +
                        $"🎵 Воспроизводит: {(_audioService.IsPlaying() ? "✅" : "❌")}\n" +
                        $"📊 Сообщений в очереди: {_queueService.GetQueueCount()}\n" +
                        $"🎤 Голосовой канал: {(Context.User as IGuildUser)?.VoiceChannel?.Name ?? "Не в канале"}";

            await ReplyAsync(status);
        }

        [Command("voice")]
        public async Task VoiceCommand([Remainder] string voiceType = "")
        {
            if (string.IsNullOrEmpty(voiceType))
            {
                var availableVoices = string.Join(", ", _queueService.GetAvailableVoices());
                var currentVoice = _queueService.GetUserVoicePreference(Context.User.Id.ToString());

                await ReplyAsync($"**🎤 Голоса:**\n" +
                               $"Доступные: {availableVoices}\n" +
                               $"Ваш текущий: {currentVoice ?? "cuphead (по умолчанию)"}\n" +
                               $"Используйте: `!voice cuphead` или `!voice grim`");
                return;
            }

            var voices = _queueService.GetAvailableVoices();
            if (voices.Contains(voiceType.ToLower()))
            {
                _queueService.SetUserVoicePreference(Context.User.Id.ToString(), voiceType.ToLower());
                await ReplyAsync($"✅ Установлен голос: `{voiceType}`");
            }
            else
            {
                await ReplyAsync($"❌ Неизвестный тип голоса. Доступные: {string.Join(", ", voices)}");
            }
        }

        [Command("skip")]
        public async Task SkipCommand()
        {
            _audioService.StopPlayback();
            await ReplyAsync("⏭️ Текущее сообщение пропущено");
        }
    }
}