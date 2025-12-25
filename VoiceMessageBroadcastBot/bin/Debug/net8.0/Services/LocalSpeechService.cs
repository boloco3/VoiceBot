using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using NAudio.Wave;
using System.Text.Json;
using System.Linq;

namespace VoiceMessageBroadcastBot.Services
{
    public class LocalSpeechService
    {
        private Dictionary<string, VoiceConfig> _voiceConfigs;
        private string _pythonPath;
        private string _voicesConfigPath;

        public LocalSpeechService()
        {
            _pythonPath = "python";
            _voicesConfigPath = "Voices/config.json";

            LoadVoiceConfigs();
            Console.WriteLine("🎤 TTS сервис инициализирован (только Cuphead и Grim)");
            DisplayAvailableVoices();
        }

        public async Task<string> SynthesizeSpeechAsync(string text, string voiceType = "cuphead")
        {
            try
            {
                Console.WriteLine($"🎤 SynthesizeSpeechAsync: '{Truncate(text, 50)}' голос: {voiceType}");

                byte[] audioData = await SynthesizeAsync(text, voiceType);

                if (audioData == null || audioData.Length == 0)
                {
                    Console.WriteLine("❌ Не удалось создать аудио");
                    return null;
                }

                string fileName = $"tts_{DateTime.Now:yyyyMMdd_HHmmss}_{Guid.NewGuid():N}.wav";
                string ttsPath = Path.Combine(Directory.GetCurrentDirectory(), "TTS");

                if (!Directory.Exists(ttsPath))
                {
                    Directory.CreateDirectory(ttsPath);
                    Console.WriteLine($"📁 Создана папка TTS: {ttsPath}");
                }

                string filePath = Path.Combine(ttsPath, fileName);

                await File.WriteAllBytesAsync(filePath, audioData);

                Console.WriteLine($"✅ Файл сохранен: {filePath} ({audioData.Length} байт)");
                return filePath;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"❌ Ошибка в SynthesizeSpeechAsync: {ex.Message}");
                return null;
            }
        }

        public async Task<string> SynthesizeSpeechAsync(string text)
        {
            return await SynthesizeSpeechAsync(text, "cuphead");
        }

        private void LoadVoiceConfigs()
        {
            _voiceConfigs = new Dictionary<string, VoiceConfig>();

            try
            {
                if (File.Exists(_voicesConfigPath))
                {
                    var json = File.ReadAllText(_voicesConfigPath);
                    var config = JsonSerializer.Deserialize<VoiceManagerConfig>(json);

                    if (config != null && config.Voices != null)
                    {
                        foreach (var voice in config.Voices)
                        {
                            if (voice.Name == "cuphead" || voice.Name == "grim")
                            {
                                _voiceConfigs[voice.Name] = voice;
                            }
                        }

                        _pythonPath = config.PythonScript ?? "python";
                        Console.WriteLine($"✅ Загружено {_voiceConfigs.Count} голосов из конфига");
                    }
                    else
                    {
                        throw new Exception("Неверный формат конфига");
                    }
                }
                else
                {
                    Console.WriteLine("⚠️ Конфиг не найден, создаем стандартные голоса");
                    InitializeDefaultVoiceSettings();
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"❌ Ошибка загрузки конфига голосов: {ex.Message}");
                InitializeDefaultVoiceSettings();
            }
        }

        private void InitializeDefaultVoiceSettings()
        {
            _voiceConfigs = new Dictionary<string, VoiceConfig>
            {
                ["cuphead"] = new VoiceConfig
                {
                    Name = "cuphead",
                    Type = "python",
                    DisplayName = "Cuphead",
                    Description = "Голос персонажа Cuphead",
                    ModelPath = "Voices/cuphead.pth",
                    Settings = new VoiceSettings { Rate = 0, Volume = 100 }
                },
                ["grim"] = new VoiceConfig
                {
                    Name = "grim",
                    Type = "python",
                    DisplayName = "Grim",
                    Description = "Голос персонажа Grim",
                    ModelPath = "Voices/grim.pth",
                    Settings = new VoiceSettings { Rate = 0, Volume = 100 }
                }
            };
        }

        private class VoiceSettings
        {
            public int Rate { get; set; }
            public int Volume { get; set; }
        }

        private class VoiceConfig
        {
            public string Name { get; set; }
            public string Type { get; set; }
            public string DisplayName { get; set; }
            public string Description { get; set; }
            public string ModelPath { get; set; }
            public VoiceSettings Settings { get; set; } = new VoiceSettings();
        }

        private class VoiceManagerConfig
        {
            public List<VoiceConfig> Voices { get; set; }
            public string PythonScript { get; set; }
            public int SampleRate { get; set; }
            public bool UseCuda { get; set; }
        }

        private void DisplayAvailableVoices()
        {
            Console.WriteLine("📢 Доступные голоса:");

            if (_voiceConfigs.Count == 0)
            {
                Console.WriteLine("   ⚠️ Нет доступных голосов!");
                return;
            }

            foreach (var voice in _voiceConfigs.Values)
            {
                if (voice.Type == "python")
                {
                    var modelExists = File.Exists(voice.ModelPath);
                    var status = modelExists ? "✅" : "❌";
                    var statusText = modelExists ? "Доступен" : "Модель не найдена";

                    Console.WriteLine($"   {status} {voice.DisplayName} ({voice.Name}): {voice.Description}");
                    Console.WriteLine($"     Файл модели: {voice.ModelPath} - {statusText}");
                }
            }

            Console.WriteLine($"   Всего голосов: {_voiceConfigs.Count}");
        }

        public async Task<byte[]> SynthesizeAsync(string text, string voiceType = "cuphead")
        {
            if (string.IsNullOrEmpty(text))
                throw new ArgumentException("Текст не может быть пустым");

            if (text.Length > 500)
                throw new ArgumentException("Текст слишком длинный (макс. 500 символов)");

            Console.WriteLine($"🎤 Синтез: '{Truncate(text, 50)}' голосом: {voiceType}");

            // Проверяем только cuphead и grim
            if (voiceType != "cuphead" && voiceType != "grim")
            {
                Console.WriteLine($"⚠️ Запрошен голос '{voiceType}', но доступны только cuphead и grim. Используем cuphead");
                voiceType = "cuphead";
            }

            if (!_voiceConfigs.ContainsKey(voiceType))
            {
                Console.WriteLine($"⚠️ Голос '{voiceType}' не найден в конфиге, используем cuphead");
                voiceType = "cuphead";
            }

            var voiceConfig = _voiceConfigs[voiceType];

            try
            {
                // Проверяем наличие модели
                if (voiceConfig.Type != "python" || !File.Exists(voiceConfig.ModelPath))
                {
                    throw new Exception($"Голос '{voiceType}' недоступен. Файл модели не найден: {voiceConfig.ModelPath}");
                }

                byte[] audioData = await UsePythonTTS(text, voiceConfig);
                return ConvertToDiscordFormat(audioData);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"❌ Ошибка синтеза: {ex.Message}");
                throw new Exception($"Не удалось синтезировать речь голосом '{voiceType}': {ex.Message}");
            }
        }

        private async Task<byte[]> UsePythonTTS(string text, VoiceConfig voiceConfig)
        {
            Console.WriteLine($"🐍 Использование Python TTS с моделью: {Path.GetFileName(voiceConfig.ModelPath)}");

            string tempAudioFile = Path.GetTempFileName() + ".wav";
            string tempTextFile = Path.GetTempFileName() + ".txt";

            await File.WriteAllTextAsync(tempTextFile, text);

            try
            {
                var process = new System.Diagnostics.Process();
                process.StartInfo.FileName = _pythonPath;
                process.StartInfo.Arguments = $"\"TTS/inference.py\" \"{text}\" \"{voiceConfig.ModelPath}\" \"{tempAudioFile}\"";
                process.StartInfo.UseShellExecute = false;
                process.StartInfo.RedirectStandardOutput = true;
                process.StartInfo.RedirectStandardError = true;
                process.StartInfo.CreateNoWindow = true;

                Console.WriteLine($"🔧 Запуск Python: {_pythonPath} {process.StartInfo.Arguments}");

                process.Start();

                string output = await process.StandardOutput.ReadToEndAsync();
                string error = await process.StandardError.ReadToEndAsync();

                await process.WaitForExitAsync();

                if (!string.IsNullOrEmpty(output))
                    Console.WriteLine($"Python output: {output}");
                if (!string.IsNullOrEmpty(error))
                    Console.WriteLine($"Python error: {error}");

                if (File.Exists(tempAudioFile))
                {
                    byte[] audioData = await File.ReadAllBytesAsync(tempAudioFile);
                    Console.WriteLine($"✅ Python TTS успешно создал аудио: {audioData.Length} байт");
                    return audioData;
                }
                else
                {
                    throw new Exception($"Python TTS не создал аудиофайл. Выход: {output}, Ошибка: {error}");
                }
            }
            finally
            {
                try
                {
                    if (File.Exists(tempTextFile)) File.Delete(tempTextFile);
                    if (File.Exists(tempAudioFile)) File.Delete(tempAudioFile);
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"⚠️ Не удалось удалить временные файлы: {ex.Message}");
                }
            }
        }

        private byte[] ConvertToDiscordFormat(byte[] wavData)
        {
            try
            {
                using (var inputStream = new MemoryStream(wavData))
                using (var reader = new WaveFileReader(inputStream))
                using (var outputStream = new MemoryStream())
                {
                    var targetFormat = new WaveFormat(48000, 16, 2);

                    using (var resampler = new MediaFoundationResampler(reader, targetFormat))
                    {
                        resampler.ResamplerQuality = 60;
                        WaveFileWriter.WriteWavFileToStream(outputStream, resampler);
                        var result = outputStream.ToArray();
                        Console.WriteLine($"🔧 Аудио конвертировано: {wavData.Length} байт → {result.Length} байт");
                        return result;
                    }
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"⚠️ Ошибка конвертации аудио: {ex.Message}");
                Console.WriteLine($"⚠️ Возвращаем оригинальные данные: {wavData.Length} байт");
                return wavData;
            }
        }

        public List<string> GetAvailableVoiceTypes()
        {
            return new List<string> { "cuphead", "grim" };
        }

        public List<VoiceInfo> GetVoiceInfos()
        {
            var voices = new List<VoiceInfo>();
            foreach (var config in _voiceConfigs.Values)
            {
                voices.Add(new VoiceInfo
                {
                    Name = config.Name,
                    DisplayName = config.DisplayName,
                    Description = config.Description,
                    Type = config.Type,
                    IsAvailable = config.Type == "python" && File.Exists(config.ModelPath)
                });
            }
            return voices;
        }

        public class VoiceInfo
        {
            public string Name { get; set; }
            public string DisplayName { get; set; }
            public string Description { get; set; }
            public string Type { get; set; }
            public bool IsAvailable { get; set; }
        }

        private string Truncate(string text, int maxLength)
        {
            if (string.IsNullOrEmpty(text) || text.Length <= maxLength)
                return text;
            return text.Substring(0, maxLength) + "...";
        }
    }
}