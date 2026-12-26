namespace Mux.Cli.Commands
{
    using System;
    using System.Collections.Generic;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Agent;
    using Mux.Core.Enums;
    using Mux.Core.Jobs;
    using Mux.Core.Models;
    using Mux.Core.Skills;
    using Mux.Core.Tools;
    using Mux.Core.Utility;
    using Mux.Localization;

    /// <summary>
    /// Runs the turns of a <c>mux print</c> run against one accumulating history: a single prompt, one turn per stdin
    /// record, or a loop's iterations. Not thread safe.
    /// </summary>
    internal sealed class PrintTurnSequence
    {
        private readonly PrintSettings _Settings;
        private readonly PrintRunOptions _Options;
        private readonly PrintRunInputs _Inputs;
        private readonly AgentLoopOptions _LoopOptions;
        private readonly SkillRuntime? _Skills;
        private int _ExitCode = 0;
        private string _LastAssistantText = string.Empty;
        private List<ConversationMessage> _LatestConversation;
        private List<ConversationMessage> _History;

        /// <summary>
        /// Initializes a new instance of the <see cref="PrintTurnSequence"/> class.
        /// </summary>
        /// <param name="settings">The parsed command settings. Must not be null.</param>
        /// <param name="options">The checked options. Must not be null.</param>
        /// <param name="inputs">The loaded run inputs. Must not be null.</param>
        /// <param name="loopOptions">The loop options, with the run's tools attached. Must not be null.</param>
        /// <param name="skills">The run's skills, or null when skills are disabled.</param>
        internal PrintTurnSequence(PrintSettings settings, PrintRunOptions options, PrintRunInputs inputs, AgentLoopOptions loopOptions, SkillRuntime? skills)
        {
            _Settings = settings;
            _Options = options;
            _Inputs = inputs;
            _LoopOptions = loopOptions;
            _Skills = skills;
            _LatestConversation = inputs.LoadedSnapshot?.ConversationHistory ?? new List<ConversationMessage>();
            _History = new List<ConversationMessage>(_LatestConversation);
        }

        /// <summary>The exit code of the turns run so far. Default: 0.</summary>
        internal int ExitCode
        {
            get => _ExitCode;
        }

        /// <summary>The last turn's answer. Empty before the first turn.</summary>
        internal string LastAssistantText
        {
            get => _LastAssistantText;
        }

        /// <summary>The conversation after the last turn, or the continued session's history before the first.</summary>
        internal List<ConversationMessage> LatestConversation
        {
            get => _LatestConversation;
        }

        /// <summary>
        /// Runs every turn.
        /// </summary>
        /// <param name="cancellationToken">A token to cancel the run.</param>
        /// <exception cref="OperationCanceledException">Thrown when the run is cancelled.</exception>
        internal async Task RunAsync(CancellationToken cancellationToken)
        {
            if (_Options.JsonlInput)
            {
                await RunInputRecordsAsync(cancellationToken).ConfigureAwait(false);
            }
            else if (_Inputs.LoopScheduler != null)
            {
                await RunLoopAsync(_Inputs.LoopScheduler, cancellationToken).ConfigureAwait(false);
            }
            else
            {
                ResolvedRuntime runtime = _Inputs.Runtime;
                _LoopOptions.ConversationHistory = _History;
                PrintTurnResult turn = await PrintTurnRunner.RunAsync(
                    PrintPromptSource.ExpandPrompt(_Options.Prompt, _Skills, runtime, cancellationToken), _LoopOptions, runtime, _Options.Plan, _Inputs.OutputSchemaJson, _Inputs.SessionId, _Settings.Verbose, cancellationToken).ConfigureAwait(false);
                _ExitCode = turn.ExitCode;
                _LatestConversation = turn.FinalConversation;
                _LastAssistantText = turn.AssistantText;
            }
        }

        /// <summary>
        /// Copies a conversation without its system messages, which the loop adds again on the next turn.
        /// </summary>
        /// <param name="conversation">The conversation. Must not be null.</param>
        /// <returns>The copy.</returns>
        internal static List<ConversationMessage> StripSystemMessages(IReadOnlyList<ConversationMessage> conversation)
        {
            List<ConversationMessage> result = new List<ConversationMessage>();
            foreach (ConversationMessage message in conversation)
            {
                if (message.Role != RoleEnum.System)
                {
                    result.Add(message);
                }
            }

            return result;
        }

        private async Task RunInputRecordsAsync(CancellationToken cancellationToken)
        {
            ResolvedRuntime runtime = _Inputs.Runtime;

            // Multi-turn: each stdin line is one user turn against the accumulating history.
            int turnCount = 0;
            string? line;
            while ((line = await Console.In.ReadLineAsync().ConfigureAwait(false)) != null)
            {
                if (string.IsNullOrWhiteSpace(line))
                {
                    continue;
                }

                string turnPrompt;
                try
                {
                    turnPrompt = PrintPromptSource.ExtractTurnPrompt(line);
                }
                catch (Exception ex)
                {
                    PrintErrorReporter.EmitRuntimeError(
                        _Options.OutputFormat,
                        PrintErrorReporter.CreateRuntimeError("invalid_input_record", ex.Message, runtime),
                        runtime.MuxSettings.IgnoreCertErrors);
                    _ExitCode = 1;
                    continue;
                }

                if (string.IsNullOrWhiteSpace(turnPrompt))
                {
                    continue;
                }

                turnCount++;
                _LoopOptions.ConversationHistory = _History;
                PrintTurnResult turn = await PrintTurnRunner.RunAsync(
                    PrintPromptSource.ExpandPrompt(turnPrompt, _Skills, runtime, cancellationToken), _LoopOptions, runtime, _Options.Plan, _Inputs.OutputSchemaJson, _Inputs.SessionId, _Settings.Verbose, cancellationToken).ConfigureAwait(false);

                if (turn.ExitCode != 0)
                {
                    _ExitCode = turn.ExitCode;
                }

                _History = StripSystemMessages(turn.FinalConversation);
                _LatestConversation = turn.FinalConversation;
                _LastAssistantText = turn.AssistantText;
            }

            if (turnCount == 0)
            {
                PrintErrorReporter.EmitBootstrapError(_Settings, "No input records were provided on stdin for --input-format jsonl."); // i18n: ignore
                _ExitCode = 1;
            }
        }

        private async Task RunLoopAsync(LoopScheduler scheduler, CancellationToken cancellationToken)
        {
            ResolvedRuntime runtime = _Inputs.Runtime;

            // A loop: every iteration is one turn against the accumulating history. Iterations never
            // overlap; the driver waits for the next fire time and exits when the loop stops.
            _LoopOptions.ExternalToolProviders ??= new List<IExternalToolProvider>();
            _LoopOptions.ExternalToolProviders.Add(new LoopToolProvider(scheduler));
            LoopDefinition created = scheduler.Create(
                PrintPromptSource.ExpandPrompt(_Options.Prompt, _Skills, runtime, cancellationToken), _Options.LoopInterval, _Settings.LoopMax);
            Console.Error.WriteLine(ConsoleMessageStyler.Notification(
                created.IsSelfPaced ? Loc.Plural("cli.print.loopStartedSelfPaced", created.MaxIterations, created.Id) : Loc.Plural("cli.print.loopStartedInterval", created.MaxIterations, created.Id, LoopCommand.FormatInterval(_Options.LoopInterval!.Value))));

            LoopDriver driver = new LoopDriver(scheduler);
            await driver.RunAsync(async (LoopDefinition loop, string iterationPrompt, CancellationToken token) =>
            {
                Console.Error.WriteLine(ConsoleMessageStyler.Notification(Loc.Plural("cli.print.loopIteration", loop.MaxIterations, loop.Id, loop.IterationCount)));
                _LoopOptions.ConversationHistory = _History;
                PrintTurnResult iteration = await PrintTurnRunner.RunAsync(
                    iterationPrompt, _LoopOptions, runtime, _Options.Plan, _Inputs.OutputSchemaJson, _Inputs.SessionId, _Settings.Verbose, token).ConfigureAwait(false);
                _ExitCode = iteration.ExitCode;
                _History = StripSystemMessages(iteration.FinalConversation);
                _LatestConversation = iteration.FinalConversation;
                _LastAssistantText = iteration.AssistantText;
                return iteration.ExitCode == 0;
            }, cancellationToken).ConfigureAwait(false);

            LoopDefinition? final = scheduler.Get(created.Id);
            if (final != null)
            {
                Console.Error.WriteLine(ConsoleMessageStyler.Notification(
                    Loc.Plural("cli.print.loopEnded", final.IterationCount, final.Id, final.StatusReason ?? final.Status.ToString().ToLowerInvariant())));
            }

            cancellationToken.ThrowIfCancellationRequested();
        }
    }
}
