namespace Mux.Cli.App
{
    using System;
    using System.Threading;
    using System.Threading.Tasks;
    using TUIKit;
    using TUIKit.Content;
    using TUIKit.Widgets;

    /// <summary>
    /// The animated thinking indicator shown in the transcript while a turn has produced no output yet.
    /// </summary>
    internal sealed class TuiThinkingIndicator
    {
        #region Private-Members

        private readonly TuiContext _Context;
        private readonly object _ThinkingSync = new object();
        private PaneLineHandle? _ThinkingHandle;
        private CancellationTokenSource? _ThinkingCts;
        private ActivityIndicator? _ThinkingIndicator;
        private bool _ThinkingActive;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="TuiThinkingIndicator"/> class.
        /// </summary>
        /// <param name="context">The state shared by the shell and its collaborators. Must not be null.</param>
        /// <exception cref="ArgumentNullException">Thrown when an argument is null.</exception>
        internal TuiThinkingIndicator(TuiContext context)
        {
            _Context = context ?? throw new ArgumentNullException(nameof(context));
        }

        #endregion

        #region Internal-Members

        /// <summary>
        /// Whether the thinking indicator is currently shown (a turn is running and has not yet produced
        /// output). Test helper.
        /// </summary>
        internal bool IsThinking
        {
            get
            {
                lock (_ThinkingSync)
                {
                    return _ThinkingActive;
                }
            }
        }

        /// <summary>
        /// The thinking phrase currently displayed, or null when the indicator is hidden. Test helper.
        /// </summary>
        internal string? CurrentThinkingMessage
        {
            get
            {
                lock (_ThinkingSync)
                {
                    return _ThinkingIndicator?.CurrentPhrase;
                }
            }
        }

        /// <summary>
        /// Shows the animated thinking indicator in the transcript.
        /// </summary>
        internal void StartThinking()
        {
            // TUIKit's ActivityIndicator owns the spinner-and-rotating-phrase state machine (its default
            // braille frames match mux's). Phrases are shuffled so the sequential rotation still feels
            // varied, the way mux's per-swap random pick did.
            ActivityIndicator indicator = new ActivityIndicator
            {
                Phrases = TuiPresentation.ShuffledThinkingPhrases()
            };
            CancellationTokenSource cts = new CancellationTokenSource();

            lock (_ThinkingSync)
            {
                // Idempotent: a second start while one is already running (e.g. a heartbeat arriving before
                // the prior indicator was dismissed) keeps the existing indicator rather than leaking it.
                if (_ThinkingActive)
                {
                    cts.Dispose();
                    return;
                }

                _ThinkingIndicator = indicator;
                _ThinkingActive = true;
                _ThinkingCts = cts;
                _ThinkingHandle = _Context.Conversation.WriteLine(Text.From(indicator.CurrentLine).Dim());
            }

            _ = AnimateThinkingAsync(cts.Token);
        }

        /// <summary>
        /// Removes the thinking indicator.
        /// </summary>
        internal void StopThinking()
        {
            CancellationTokenSource? cts;
            lock (_ThinkingSync)
            {
                if (!_ThinkingActive)
                {
                    return;
                }

                _ThinkingActive = false;
                _ThinkingHandle?.Update(StyledText.Empty);
                _ThinkingHandle = null;
                _ThinkingIndicator = null;
                cts = _ThinkingCts;
                _ThinkingCts = null;
            }

            try
            {
                cts?.Cancel();
                cts?.Dispose();
            }
            catch (ObjectDisposedException)
            {
            }
        }

        #endregion

        #region Private-Methods

        private async Task AnimateThinkingAsync(CancellationToken cancellationToken)
        {
            try
            {
                while (!cancellationToken.IsCancellationRequested)
                {
                    await Task.Delay(130, cancellationToken).ConfigureAwait(false);

                    lock (_ThinkingSync)
                    {
                        if (!_ThinkingActive || _ThinkingHandle == null || _ThinkingIndicator == null)
                        {
                            return;
                        }

                        // The indicator advances its spinner every tick and rotates the phrase on its own
                        // schedule (default every 30 ticks ≈ four seconds).
                        _ThinkingIndicator.Tick();
                        _ThinkingHandle.Update(Text.From(_ThinkingIndicator.CurrentLine).Dim());
                    }
                }
            }
            catch (OperationCanceledException)
            {
            }
        }

        #endregion
    }
}
