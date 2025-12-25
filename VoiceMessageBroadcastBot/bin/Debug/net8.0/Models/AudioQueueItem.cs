namespace VoiceMessageBroadcastBot.Models
{
    public class AudioQueueItem
    {
        public string UserId { get; set; }
        public string Username { get; set; }
        public string Text { get; set; }
        public string VoiceType { get; set; }
        public bool IsPlayed { get; set; }

        public string GetInfo()
        {
            return $"{Username}: {Text} (голос: {VoiceType})";
        }
    }
}