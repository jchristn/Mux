namespace Mux.Server.Routes
{
    using System;
    using System.Collections.Generic;
    using Mux.Core.Sessions;
    using Mux.Server.Models;

    /// <summary>
    /// Maps session snapshots to their wire shapes and applies supplied labels and tags to a snapshot.
    /// <para>Thread safety: stateless.</para>
    /// </summary>
    public static class SessionDtoMapper
    {
        #region Public-Methods

        /// <summary>
        /// The list summary of a session.
        /// </summary>
        /// <param name="snapshot">The session.</param>
        /// <returns>The summary.</returns>
        /// <exception cref="ArgumentNullException">snapshot is null.</exception>
        public static SessionSummary ToSummary(SessionSnapshot snapshot)
        {
            if (snapshot == null) throw new ArgumentNullException(nameof(snapshot));
            return new SessionSummary
            {
                Id = snapshot.Id,
                Title = snapshot.Title,
                EndpointName = snapshot.EndpointName,
                Model = snapshot.Model,
                CreatedUtc = snapshot.CreatedUtc,
                UpdatedUtc = snapshot.UpdatedUtc,
                MessageCount = snapshot.ConversationHistory.Count,
                WorkingDirectory = snapshot.WorkingDirectory ?? String.Empty,
                Labels = new List<string>(snapshot.Labels),
                Tags = ToTags(snapshot.Tags)
            };
        }

        /// <summary>
        /// The full transcript of a session.
        /// </summary>
        /// <param name="snapshot">The session.</param>
        /// <returns>The detail.</returns>
        /// <exception cref="ArgumentNullException">snapshot is null.</exception>
        public static SessionDetailDto ToDetail(SessionSnapshot snapshot)
        {
            if (snapshot == null) throw new ArgumentNullException(nameof(snapshot));
            SessionDetailDto detail = new SessionDetailDto
            {
                Id = snapshot.Id,
                Title = snapshot.Title,
                EndpointName = snapshot.EndpointName,
                Model = snapshot.Model,
                WorkingDirectory = snapshot.WorkingDirectory ?? String.Empty,
                Labels = new List<string>(snapshot.Labels),
                Tags = ToTags(snapshot.Tags)
            };
            detail.Messages.AddRange(ChatMessageMapper.ToDtoList(snapshot.ConversationHistory));
            return detail;
        }

        /// <summary>
        /// Add labels and tags to a snapshot in place through the shared normalization rules, skipping any that fail.
        /// Labels dedupe case-insensitively; a tag replaces the value of an existing tag with the same key.
        /// </summary>
        /// <param name="snapshot">The session to change.</param>
        /// <param name="labels">Labels to add, or null.</param>
        /// <param name="tags">Tags to set, or null.</param>
        /// <exception cref="ArgumentNullException">snapshot is null.</exception>
        public static void ApplyMetadata(SessionSnapshot snapshot, IEnumerable<string>? labels, IEnumerable<SessionTagDto>? tags)
        {
            if (snapshot == null) throw new ArgumentNullException(nameof(snapshot));
            foreach (string raw in labels ?? new List<string>())
            {
                if (!SessionMetadataNormalizer.TryNormalizeLabel(raw, out string normalized, out _)) continue;
                if (!snapshot.Labels.Exists(l => String.Equals(l, normalized, StringComparison.OrdinalIgnoreCase))) snapshot.Labels.Add(normalized);
            }

            foreach (SessionTagDto raw in tags ?? new List<SessionTagDto>())
            {
                if (raw == null) continue;
                if (!SessionMetadataNormalizer.TryNormalizeTagKey(raw.Key, out string key, out _)) continue;
                if (!SessionMetadataNormalizer.TryNormalizeTagValue(raw.Value, out string value, out _)) continue;
                SessionTag? existing = snapshot.Tags.Find(t => String.Equals(t.Key, key, StringComparison.OrdinalIgnoreCase));
                if (existing != null) existing.Value = value;
                else snapshot.Tags.Add(new SessionTag(key, value));
            }
        }

        #endregion

        #region Private-Methods

        private static List<SessionTagDto> ToTags(IEnumerable<SessionTag> tags)
        {
            List<SessionTagDto> dtos = new List<SessionTagDto>();
            foreach (SessionTag tag in tags) dtos.Add(new SessionTagDto { Key = tag.Key, Value = tag.Value });
            return dtos;
        }

        #endregion
    }
}
