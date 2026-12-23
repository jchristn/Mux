namespace Mux.Core.Verify
{
    using System.Text;

    internal sealed class OutputTailBuffer
    {
        private readonly object _Sync = new object();
        private readonly StringBuilder _Text = new StringBuilder();
        private readonly int _Limit;
        private readonly string _Marker;
        private bool _Truncated;

        internal OutputTailBuffer(int limit, string marker)
        {
            _Limit = limit;
            _Marker = marker;
        }

        internal bool Truncated
        {
            get { lock (_Sync) { return _Truncated; } }
        }

        internal void AppendLine(string line)
        {
            lock (_Sync)
            {
                _Text.Append(line).Append('\n');
                if (_Text.Length > _Limit)
                {
                    _Text.Remove(0, _Text.Length - _Limit);
                    _Truncated = true;
                }
            }
        }

        public override string ToString()
        {
            lock (_Sync)
            {
                return _Truncated ? _Marker + _Text.ToString() : _Text.ToString();
            }
        }
    }
}
