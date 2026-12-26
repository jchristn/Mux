namespace Mux.Core.Jobs
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using Mux.Core.Enums;
    using Mux.Core.Models;

    /// <summary>
    /// A job manager's jobs in scheduling order, with the numbering of new jobs and the focused job.
    /// <para>Thread safety: not thread-safe; the job manager holds its lock around every use.</para>
    /// </summary>
    internal sealed class JobList
    {
        #region Private-Members

        private readonly List<Job> _Jobs = new List<Job>();
        private int _NextJobNumber = 1;
        private string? _FocusedJobId = null;

        #endregion

        #region Internal-Members

        /// <summary>The live list in scheduling order; not a copy.</summary>
        internal List<Job> Items => _Jobs;

        /// <summary>The focused job, or null when no job has focus.</summary>
        internal Job? Focused => Find(_FocusedJobId);

        #endregion

        #region Internal-Methods

        /// <summary>
        /// Creates a job with the next id and appends it. The first job takes the focus.
        /// </summary>
        /// <param name="sessionId">The owning session id.</param>
        /// <param name="prompt">The prompt; its first line becomes the title.</param>
        /// <param name="approvalPolicy">The per-job approval policy.</param>
        /// <param name="conversationHistory">History to fork; the focused job's history is used when null.</param>
        /// <param name="configure">Called with the new job before it is appended. Null skips it.</param>
        /// <returns>The new job.</returns>
        internal Job AddNew(
            string sessionId,
            string prompt,
            ApprovalPolicyEnum approvalPolicy,
            IEnumerable<ConversationMessage>? conversationHistory,
            Action<Job>? configure)
        {
            string id = "j" + _NextJobNumber.ToString();
            _NextJobNumber++;

            IEnumerable<ConversationMessage>? effectiveHistory = conversationHistory ?? Focused?.ConversationHistory;
            Job job = new Job(
                id,
                sessionId,
                CreateTitle(prompt),
                prompt,
                approvalPolicy,
                effectiveHistory);
            job.ParentContext = Activity.Current?.Context ?? default(ActivityContext);
            configure?.Invoke(job);

            _Jobs.Add(job);
            if (_FocusedJobId == null)
            {
                _FocusedJobId = job.Id;
            }

            return job;
        }

        /// <summary>Finds a job by id.</summary>
        /// <param name="jobId">The job id, or null.</param>
        /// <returns>The job, or null.</returns>
        internal Job? Find(string? jobId)
        {
            if (jobId == null)
            {
                return null;
            }

            foreach (Job job in _Jobs)
            {
                if (string.Equals(job.Id, jobId, StringComparison.Ordinal))
                {
                    return job;
                }
            }

            return null;
        }

        /// <summary>Finds a job's position.</summary>
        /// <param name="jobId">The job id.</param>
        /// <returns>The zero-based index, or -1.</returns>
        internal int IndexOf(string jobId)
        {
            int currentIndex = -1;
            for (int i = 0; i < _Jobs.Count; i++)
            {
                if (string.Equals(_Jobs[i].Id, jobId, StringComparison.Ordinal))
                {
                    currentIndex = i;
                    break;
                }
            }

            return currentIndex;
        }

        /// <summary>Moves a job to another position.</summary>
        /// <param name="currentIndex">Its index.</param>
        /// <param name="newIndex">The destination index, within the list.</param>
        internal void Move(int currentIndex, int newIndex)
        {
            Job job = _Jobs[currentIndex];
            _Jobs.RemoveAt(currentIndex);
            _Jobs.Insert(newIndex, job);
        }

        /// <summary>Gives a job the focus.</summary>
        /// <param name="job">A job in this list.</param>
        internal void Focus(Job job)
        {
            _FocusedJobId = job.Id;
        }

        #endregion

        #region Private-Methods

        private static string CreateTitle(string prompt)
        {
            string trimmed = prompt.Trim();
            int newlineIndex = trimmed.IndexOfAny(new[] { '\r', '\n' });
            if (newlineIndex >= 0)
            {
                trimmed = trimmed.Substring(0, newlineIndex);
            }

            if (trimmed.Length <= 60)
            {
                return trimmed;
            }

            return trimmed.Substring(0, 57) + "...";
        }

        #endregion
    }
}
