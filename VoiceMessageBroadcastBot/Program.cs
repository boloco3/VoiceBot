using VoiceMessageBroadcastBot.Services;
using Discord;
using Discord.Commands;
using Discord.WebSocket;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using System;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;

namespace VoiceMessageBroadcastBot
{
    class Program
    {
        private static DiscordSocketClient _client;
        private static CommandService _commands;
        private static IServiceProvider _services;
        private static IConfiguration _config;

        static async Task Main(string[] args)
        {
            Console.WriteLine("🚀 Запуск VoiceMessageBroadcastBot...");
            Console.WriteLine("=====================================\n");

            try
            {
                // 1. ЗАГРУЗКА КОНФИГУРАЦИИ
                _config = new ConfigurationBuilder()
                    .SetBasePath(Directory.GetCurrentDirectory())
                    .AddJsonFile("appsettings.json")
                    .Build();

                var token = _config["Discord:Token"];
                string prefix = _config["Discord:Prefix"] ?? "!";

                // ПРОВЕРКА ТОКЕНА
                if (string.IsNullOrEmpty(token) || token.Contains("ВАШ_ТОКЕН"))
                {
                    Console.WriteLine("❌ ОШИБКА: Токен не установлен в appsettings.json!");
                    Console.WriteLine("   Замените 'ВАШ_ТОКЕН_ЗДЕСЬ' на реальный токен бота.");
                    Console.WriteLine("   Получите токен на: https://discord.com/developers/applications");
                    Console.ReadKey();
                    return;
                }

                Console.WriteLine("✅ Конфигурация загружена");
                Console.WriteLine($"   • Префикс команд: {prefix}");
                Console.WriteLine($"   • Токен: {token.Substring(0, Math.Min(5, token.Length))}...");

                // 2. СОЗДАНИЕ КЛИЕНТОВ И СЕРВИСОВ
                Console.WriteLine("\n🔄 Создание сервисов...");

                _client = new DiscordSocketClient(new DiscordSocketConfig
                {
                    GatewayIntents = GatewayIntents.All,
                    LogLevel = LogSeverity.Info,
                    ConnectionTimeout = 30000, // 30 секунд вместо стандартных 15
                    MessageCacheSize = 100,
                    AlwaysDownloadUsers = true
                });

                _commands = new CommandService(new CommandServiceConfig
                {
                    LogLevel = LogSeverity.Info,
                    CaseSensitiveCommands = false,
                    DefaultRunMode = RunMode.Async
                });

                // 3. СОЗДАНИЕ СЕРВИСОВ
                var audioQueueService = new AudioQueueService();
                var speechService = new LocalSpeechService();
                var audioService = new SimpleAudioService(); // ДОБАВЛЕНО!

                Console.WriteLine("   • Создан сервис очереди аудио");
                Console.WriteLine("   • Создан TTS сервис");
                Console.WriteLine("   • Создан аудио сервис"); // ДОБАВЛЕНО!

                // 4. НАСТРОЙКА DEPENDENCY INJECTION
                _services = new ServiceCollection()
                    .AddSingleton(_config)
                    .AddSingleton(_client)
                    .AddSingleton(_commands)
                    .AddSingleton(audioQueueService)
                    .AddSingleton(speechService)
                    .AddSingleton(audioService) // ДОБАВЛЕНО!
                    .AddSingleton<PrivateMessageService>() // РЕГИСТРИРУЕМ КАК СЕРВИС!
                    .BuildServiceProvider();

                Console.WriteLine("✅ Сервисы созданы");

                // 5. ПОДПИСКА НА СОБЫТИЯ
                _client.Log += LogAsync;
                _client.Ready += ReadyAsync;
                _client.MessageReceived += HandleCommandAsync;
                Console.WriteLine("✅ События зарегистрированы");

                // 6. РЕГИСТРАЦИЯ КОМАНД
                Console.WriteLine("\n🔄 Регистрация команд...");
                try
                {
                    await _commands.AddModulesAsync(Assembly.GetEntryAssembly(), _services);
                    Console.WriteLine($"✅ Модули команд зарегистрированы");
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"❌ Ошибка регистрации команд: {ex.Message}");
                    Console.WriteLine("   Бот продолжит работу с базовыми функциями");
                }

                // 7. ИНИЦИАЛИЗАЦИЯ СЕРВИСА ЛИЧНЫХ СООБЩЕНИЙ
                // ИСПРАВЛЕНО: Получаем сервис из DI контейнера
                var privateMessageService = _services.GetRequiredService<PrivateMessageService>();
                privateMessageService.Initialize();
                Console.WriteLine("✅ Сервис ЛС инициализирован с поддержкой TTS и аудио");

                // 8. ПОДКЛЮЧЕНИЕ К DISCORD
                Console.WriteLine("\n🔗 Подключение к Discord...");
                await _client.LoginAsync(TokenType.Bot, token);
                await _client.StartAsync();

                // 9. ОЖИДАНИЕ
                Console.WriteLine("\n" + new string('=', 50));
                Console.WriteLine("✅ Бот успешно запущен!");
                Console.WriteLine("   Используйте Ctrl+C для остановки");
                Console.WriteLine(new string('=', 50) + "\n");

                await Task.Delay(-1);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"\n❌ КРИТИЧЕСКАЯ ОШИБКА: {ex.Message}");
                Console.WriteLine("   Детали ошибки:");
                Console.WriteLine($"   {ex.StackTrace}");
                Console.WriteLine("\nНажмите любую клавишу для выхода...");
                Console.ReadKey();
            }
        }

        private static async Task HandleCommandAsync(SocketMessage messageParam)
        {
            // Игнорируем системные сообщения и сообщения от ботов
            if (!(messageParam is SocketUserMessage message) || message.Author.IsBot)
                return;

            string prefix = _config["Discord:Prefix"] ?? "!";
            int argPos = 0;

            // Проверяем, начинается ли сообщение с префикса команды
            if (message.HasStringPrefix(prefix, ref argPos))
            {
                var context = new SocketCommandContext(_client, message);
                var result = await _commands.ExecuteAsync(context, argPos, _services);

                // Логируем ошибки команд (кроме "команда не найдена")
                if (!result.IsSuccess && result.Error != CommandError.UnknownCommand)
                {
                    Console.WriteLine($"⚠️  Ошибка команды '{message.Content}': {result.ErrorReason}");

                    // Отправляем пользователю сообщение об ошибке
                    if (result.ErrorReason.Contains("User not found") ||
                        result.ErrorReason.Contains("не найден"))
                    {
                        await context.Channel.SendMessageAsync($"❌ {result.ErrorReason}");
                    }
                }
                else if (result.IsSuccess)
                {
                    // Логируем успешное выполнение команды
                    Console.WriteLine($"✅ Команда выполнена: {message.Author.Username} -> {message.Content}");
                }
            }
        }

        private static Task ReadyAsync()
        {
            Console.WriteLine($"\n" + new string('☆', 60));
            Console.WriteLine($"🎉 БОТ УСПЕШНО ПОДКЛЮЧЕН!");
            Console.WriteLine(new string('☆', 60));

            Console.WriteLine($"\n📋 ИНФОРМАЦИЯ О БОТЕ:");
            Console.WriteLine($"   • Имя: {_client.CurrentUser.Username}#{_client.CurrentUser.Discriminator}");
            Console.WriteLine($"   • ID: {_client.CurrentUser.Id}");
            Console.WriteLine($"   • Серверов: {_client.Guilds.Count}");
            Console.WriteLine($"   • Префикс команд: {_config["Discord:Prefix"] ?? "!"}");

            Console.WriteLine($"\n🔧 РЕЖИМ РАБОТЫ:");
            Console.WriteLine($"   ✅ Прием текстовых сообщений в ЛС");
            Console.WriteLine($"   ✅ Преобразование текста в речь (TTS)");
            Console.WriteLine($"   ✅ Управление очередью воспроизведения");
            Console.WriteLine($"   ✅ Все текстовые команды");
            Console.WriteLine($"   ⚠️  Голосовое подключение - тестовый режим");

            Console.WriteLine($"\n💡 КОМАНДЫ:");
            Console.WriteLine($"   • На сервере: {_config["Discord:Prefix"] ?? "!"}help");
            Console.WriteLine($"   • В ЛС: напишите 'help' или 'voices' для списка голосов");

            Console.WriteLine($"\n📢 КАК НАЧАТЬ:");
            Console.WriteLine($"   1. Напишите боту в ЛС 'voices' для выбора голоса");
            Console.WriteLine($"   2. Отправьте любой текст в ЛС для озвучки");
            Console.WriteLine($"   3. На сервере введите '{_config["Discord:Prefix"] ?? "!"}join' для подключения");
            Console.WriteLine($"   4. Аудио автоматически начнет воспроизводиться!");

            Console.WriteLine($"\n" + new string('☆', 60));

            return Task.CompletedTask;
        }

        private static Task LogAsync(LogMessage log)
        {
            // Настраиваем цвета для разных уровней логирования
            Console.ForegroundColor = log.Severity switch
            {
                LogSeverity.Critical => ConsoleColor.DarkRed,
                LogSeverity.Error => ConsoleColor.Red,
                LogSeverity.Warning => ConsoleColor.Yellow,
                LogSeverity.Info => ConsoleColor.Blue,
                LogSeverity.Verbose => ConsoleColor.Gray,
                LogSeverity.Debug => ConsoleColor.DarkGray,
                _ => ConsoleColor.White
            };

            // Форматируем вывод логов
            var source = log.Source.PadRight(15);
            var message = log.Message.Length > 100 ? log.Message.Substring(0, 100) + "..." : log.Message;

            Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] [{log.Severity}] {source}: {message}");
            Console.ResetColor();

            return Task.CompletedTask;
        }
    }
}



//D:\cod\VoiceMessageBroadcastBot