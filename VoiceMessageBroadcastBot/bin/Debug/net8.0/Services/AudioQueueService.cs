using System;
using System.Collections.Generic;
using System.Linq;
using VoiceMessageBroadcastBot.Models;

namespace VoiceMessageBroadcastBot.Services
{
    public class AudioQueueService
    {
        private readonly List<AudioQueueItem> _audioQueue = new List<AudioQueueItem>();
        private AudioQueueItem _currentPlaying = null;
        private readonly Dictionary<string, string> _userVoicePreferences = new Dictionary<string, string>();

        public AudioQueueItem AddToQueue(string userId, string username, string text, string voiceType = null)
        {
            if (string.IsNullOrEmpty(voiceType))
            {
                voiceType = GetUserVoicePreference(userId) ?? "cuphead";
            }

            var item = new AudioQueueItem
            {
                UserId = userId,
                Username = username,
                Text = text,
                VoiceType = voiceType
            };

            _audioQueue.Add(item);
            Console.WriteLine($"📥 Добавлено в очередь: {item.GetInfo()}");
            Console.WriteLine($"📊 Размер очереди: {_audioQueue.Count}");

            return item;
        }

        public AudioQueueItem GetNext()
        {
            var nextItem = _audioQueue.FirstOrDefault(item => !item.IsPlayed);

            if (nextItem != null)
            {
                nextItem.IsPlayed = true;
                _currentPlaying = nextItem;
                Console.WriteLine($"▶️  Начинаем воспроизведение: {nextItem.GetInfo()}");
            }

            return nextItem;
        }

        public AudioQueueItem GetCurrent()
        {
            return _currentPlaying;
        }

        public void StopCurrent()
        {
            if (_currentPlaying != null)
            {
                Console.WriteLine($"⏹️  Остановлено: {_currentPlaying.GetInfo()}");
                _currentPlaying = null;
            }
        }

        public string GetQueueInfo()
        {
            var total = _audioQueue.Count;
            var played = _audioQueue.Count(item => item.IsPlayed);
            var remaining = total - played;
            var current = _currentPlaying?.GetInfo() ?? "ничего";

            return $"**📊 Очередь воспроизведения:**\n" +
                   $"▶️  Сейчас: {current}\n" +
                   $"⏳ Осталось: {remaining} сообщений\n" +
                   $"✅ Озвучено: {played} сообщений\n" +
                   $"📁 Всего: {total} сообщений";
        }

        public List<AudioQueueItem> GetAllTracks()
        {
            return new List<AudioQueueItem>(_audioQueue);
        }

        public void ClearQueue()
        {
            _audioQueue.Clear();
            _currentPlaying = null;
            Console.WriteLine("🗑️  Очередь очищена");
        }

        public int GetQueueCount()
        {
            return _audioQueue.Count(item => !item.IsPlayed);
        }

        public void SetUserVoicePreference(string userId, string voiceType)
        {
            _userVoicePreferences[userId] = voiceType;
            Console.WriteLine($"🎤 Установлен голос '{voiceType}' для пользователя {userId}");
        }

        public string GetUserVoicePreference(string userId)
        {
            return _userVoicePreferences.ContainsKey(userId) ? _userVoicePreferences[userId] : null;
        }

        public List<string> GetAvailableVoices()
        {
            return new List<string> { "cuphead", "grim" };
        }
    }
}