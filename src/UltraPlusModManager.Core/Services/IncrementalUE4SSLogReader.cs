using System;
using System.IO;
using System.Text;

namespace UltraPlusModManager.Services
{
    public sealed class IncrementalUE4SSLogReader
    {
        private static readonly byte[] Marker = Encoding.UTF8.GetBytes("[UltraExtensions]");
        private readonly byte[] _buffer = new byte[8192];
        private string _path = string.Empty;
        private DateTime _creationTimeUtc;
        private DateTime _lastWriteTimeUtc;
        private long _observedLength;
        private long _position;
        private int _matchedBytes;
        private bool _detected;

        public void Reset()
        {
            _path = string.Empty;
            _position = 0;
            _matchedBytes = 0;
            _detected = false;
            _observedLength = 0;
            _creationTimeUtc = default;
            _lastWriteTimeUtc = default;
        }

        public bool Check(string path, DateTime? processStartTime)
        {
            var file = new FileInfo(path);
            if (!file.Exists || (processStartTime.HasValue && file.LastWriteTimeUtc < processStartTime.Value.ToUniversalTime()))
            {
                Reset();
                return false;
            }

            if (!string.Equals(_path, file.FullName, StringComparison.OrdinalIgnoreCase) ||
                _creationTimeUtc != file.CreationTimeUtc || file.Length < _observedLength ||
                (file.Length == _observedLength && file.LastWriteTimeUtc != _lastWriteTimeUtc))
            {
                Reset();
            }

            _path = file.FullName;
            _creationTimeUtc = file.CreationTimeUtc;
            _lastWriteTimeUtc = file.LastWriteTimeUtc;
            _observedLength = file.Length;
            if (_detected || _position == file.Length) return _detected;

            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            stream.Seek(_position, SeekOrigin.Begin);
            // Bound work per poll even when the first scan encounters a very large log.
            var remaining = (int)Math.Min(256 * 1024, Math.Max(0, file.Length - _position));
            while (remaining > 0)
            {
                var count = stream.Read(_buffer, 0, Math.Min(_buffer.Length, remaining));
                if (count == 0) break;
                for (var index = 0; index < count; index++)
                {
                    var value = _buffer[index];
                    // The marker has no internal '['; a mismatch can only restart at '['.
                    _matchedBytes = value == Marker[_matchedBytes]
                        ? _matchedBytes + 1
                        : value == Marker[0] ? 1 : 0;
                    if (_matchedBytes == Marker.Length)
                    {
                        _detected = true;
                        return true;
                    }
                }
                _position += count;
                remaining -= count;
            }
            return false;
        }
    }
}