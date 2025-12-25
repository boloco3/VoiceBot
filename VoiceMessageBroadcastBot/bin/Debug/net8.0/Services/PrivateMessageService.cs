using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Discord;
using Discord.WebSocket;
using VoiceMessageBroadcastBot.Services;

namespace VoiceMessageBroadcastBot.Services
{
    public class PrivateMessageService
    {
        private readonly DiscordSocketClient _client;
        private readonly AudioQueueService _queueService;
        private readonly LocalSpeechService _speechService;
        private readonly SimpleAudioService _audioService;

        public PrivateMessageService(
            DiscordSocketClient client,
            AudioQueueService queueService,
            LocalSpeechService speechService,
            SimpleAudioService audioService)
        {
            _client = client;
            _queueService = queueService;
            _speechService = speechService;
            _audioService = audioService;
        }

        public void Initialize()
        {
            _client.MessageReceived += HandlePrivateMessageAsync;
            Console.WriteLine("✅ Сервис ЛС инициализирован (только cuphead и grim)");
        }

        private async Task HandlePrivateMessageAsync(SocketMessage message)
        {
            if (message.Author.IsBot || message.Channel is not ISocketPrivateChannel)
                return;

            Console.WriteLine($"📨 ЛС от {message.Author.Username}: {message.Content}");

            if (!string.IsNullOrEmpty(message.Content))
            {
                await HandleCommandOrTextAsync(message.Author, message.Content);
            }
        }

        private async Task HandleCommandOrTextAsync(SocketUser user, string content)
        {
            content = content.Trim();

            if (content.ToLower().StartsWith("!voice"))
            {
                await HandleVoiceCommand(user, content);
                return;
            }

            if (content.ToLower() == "voices" || content.ToLower() == "!voices")
            {
                await HandleVoicesList(user);
                return;
            }

            if (content.ToLower() == "help" || content.ToLower() == "!help")
            {
                await HandleHelpCommand(user);
                return;
            }

            if (content.ToLower() == "queue" || content.ToLower() == "!queue")
            {
                await HandleQueueStatus(user);
                return;
            }

            await HandleTextForSynthesis(user, content);
        }

        private async Task HandleVoiceCommand(SocketUser user, string content)
        {
            var parts = content.Split(' ', StringSplitOptions.RemoveEmptyEntries);

            if (parts.Length < 2)
            {
                await user.SendMessageAsync("❌ **Использование:** `!voice [тип]`\n\n" +
                                           "**Доступные типы:**\n" +
                                           "• `cuphead` - Голос Cuphead\n" +
                                           "• `grim` - Голос Grim\n\n" +
                                           "**Пример:** `!voice cuphead`");
                return;
            }

            var voiceType = parts[1].ToLower();

            // ПРЯМАЯ ПРОВЕРКА (на всякий случай)
            if (voiceType != "cuphead" && voiceType != "grim")
            {
                await user.SendMessageAsync($"❌ **Неизвестный тип голоса:** `{voiceType}`\n\n" +
                                           $"**Доступные типы:** `cuphead`, `grim`\n\n" +
                                           "Используйте `voices` для получения списка с описанием.");
                return;
            }

            _queueService.SetUserVoicePreference(user.Id.ToString(), voiceType);

            await user.SendMessageAsync($"✅ **Установлен голос:** `{voiceType}`\n\n" +
                                       $"Следующие ваши сообщения будут озвучены этим голосом.\n" +
                                       $"Используйте `voices` для просмотра всех доступных голосов.");
        }

        private async Task HandleVoicesList(SocketUser user)
        {
            var voicesInfo = @"**🎤 ДОСТУПНЫЕ ГОЛОСА:**

• **`cuphead`** - Голос персонажа Cuphead
• **`grim`** - Голос персонажа Grim

**ИСПОЛЬЗОВАНИЕ:**
`!voice cuphead` - установить голос Cuphead
`!voice grim` - установить голос Grim

**СОХРАНЕНИЕ:**
Выбранный голос сохраняется до перезапуска бота.";

            await user.SendMessageAsync(voicesInfo);
        }

        private async Task HandleHelpCommand(SocketUser user)
        {
            var helpText = @"**📋 КАК ИСПОЛЬЗОВАТЬ БОТА:**

**1. ОТПРАВЬТЕ ТЕКСТ В ЛС**
Просто напишите сообщение боту - оно добавится в очередь.

**2. ВЫБЕРИТЕ ГОЛОС**
`!voice [тип]` - выбрать голос для озвучки (cuphead или grim)
`voices` - список всех доступных голосов

**3. НА СЕРВЕРЕ**
`!join` - подключить бота к голосовому каналу
`!play` - начать озвучку сообщений из очереди
`!queue` - показать очередь сообщений
`!skip` - пропустить текущее сообщение
`!stop` - остановить воспроизведение

**4. ИНФОРМАЦИЯ**
`queue` - ваши сообщения в очереди
`help` - это сообщение

**⚠️ ВАЖНО:**
• Максимальная длина сообщения: 500 символов
• Голос сохраняется до перезапуска бота
• Для работы нужен подключенный бот к голосовому каналу";

            await user.SendMessageAsync(helpText);
        }

        private async Task HandleQueueStatus(SocketUser user)
        {
            var userId = user.Id.ToString();
            var allTracks = _queueService.GetAllTracks();
            var userTracks = allTracks.FindAll(t => t.UserId == userId);

            if (userTracks.Count == 0)
            {
                await user.SendMessageAsync("📭 **У вас нет сообщений в очереди.**\n" +
                                          "Просто отправьте текст в этом чате, чтобы добавить его.");
                return;
            }

            var response = $"**📊 ВАШИ СООБЩЕНИЯ В ОЧЕРЕДИ ({userTracks.Count}):**\n\n";

            for (int i = 0; i < userTracks.Count; i++)
            {
                var track = userTracks[i];
                var status = track.IsPlayed ? "✅ Озвучено" : "⏳ В ожидании";
                var preview = track.Text.Length > 30 ? track.Text.Substring(0, 30) + "..." : track.Text;

                response += $"**{i + 1}.** `{track.VoiceType}` - \"{preview}\"\n";
                response += $"     {status}\n\n";
            }

            response += $"📊 **Общая очередь:** {_queueService.GetQueueCount()} сообщений";

            await user.SendMessageAsync(response);
        }

        private async Task HandleTextForSynthesis(SocketUser user, string content)
        {
            if (content.Length > 500)
            {
                await user.SendMessageAsync("❌ **Сообщение слишком длинное!**\n\n" +
                                          $"Длина: {content.Length} символов\n" +
                                          "Максимум: 500 символов\n\n" +
                                          "Разбейте сообщение на несколько частей.");
                return;
            }

            // ВАЖНО: cuphead по умолчанию, а не male
            var voiceType = _queueService.GetUserVoicePreference(user.Id.ToString()) ?? "cuphead";

            try
            {
                byte[] audioData = await _speechService.SynthesizeAsync(content, voiceType);

                _audioService.EnqueueAudio(audioData, $"Текст от {user.Username}");

                var queueItem = _queueService.AddToQueue(
                    user.Id.ToString(),
                    user.Username,
                    content,
                    voiceType
                );

                queueItem.IsPlayed = true;

                Console.WriteLine($"🔊 Аудио синтезировано и отправлено в очередь: {user.Username}");
                Console.WriteLine($"   Длина: {content.Length} символов");
                Console.WriteLine($"   Голос: {voiceType}");
                Console.WriteLine($"   Аудио: {audioData.Length / 1024} KB");

                await user.SendMessageAsync(
                    $"✅ **ТЕКСТ ОЗВУЧЕН!**\n\n" +
                    $"📝 **Сообщение:**\n" +
                    $"\"{TruncateText(content, 100)}\"\n\n" +
                    $"🎤 **Голос:** `{voiceType}`\n" +
                    $"🔊 **Статус:** Отправлено на воспроизведение\n" +
                    $"⏱️ **Время:** {DateTime.Now:HH:mm:ss}\n\n" +
                    $"⏹️ **ОСТАНОВИТЬ:** `!stop` на сервере"
                );
            }
            catch (Exception ex)
            {
                await user.SendMessageAsync($"❌ **ОШИБКА ОЗВУЧКИ:** {ex.Message}");
                Console.WriteLine($"❌ Ошибка синтеза: {ex.Message}");
            }
        }

        private string TruncateText(string text, int maxLength)
        {
            if (string.IsNullOrEmpty(text) || text.Length <= maxLength)
                return text ?? "";
            return text.Substring(0, maxLength) + "...";
        }
    }
}