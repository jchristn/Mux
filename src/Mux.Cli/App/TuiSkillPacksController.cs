namespace Mux.Cli.App
{
    using System;
    using System.Collections.Generic;
    using System.Threading.Tasks;

    /// <summary>
    /// The skill pack browser and installer of the interactive shell.
    /// </summary>
    internal sealed class TuiSkillPacksController
    {
        #region Private-Members

        private readonly ITuiShell _Shell;
        private readonly TuiContext _Context;
        private Mux.Core.Skills.Packaging.SkillPackCatalog? _PackCatalog;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="TuiSkillPacksController"/> class.
        /// </summary>
        /// <param name="shell">The shell that hosts the terminal session. Must not be null.</param>
        /// <param name="context">The state shared by the shell and its collaborators. Must not be null.</param>
        /// <exception cref="ArgumentNullException">Thrown when an argument is null.</exception>
        internal TuiSkillPacksController(ITuiShell shell, TuiContext context)
        {
            _Shell = shell ?? throw new ArgumentNullException(nameof(shell));
            _Context = context ?? throw new ArgumentNullException(nameof(context));
        }

        #endregion

        #region Internal-Members

        /// <summary>
        /// The skill packs <c>/packs</c> installs from. Defaults to the packs embedded in mux; tests set their own.
        /// </summary>
        internal Mux.Core.Skills.Packaging.SkillPackCatalog PackCatalog
        {
            get => _PackCatalog ?? Mux.Core.Skills.Packaging.SkillPackCatalog.Embedded;
            set => _PackCatalog = value;
        }

        /// <summary>
        /// "/packs [list | show &lt;pack&gt; | install &lt;pack&gt; [skill] [--force] | remove &lt;pack&gt; [skill] [--force]]".
        /// </summary>
        internal void HandlePacksArgument(string argument)
        {
            if (_Context.SkillRuntime == null)
            {
                _Shell.WriteNotice("Skills are disabled (settings.json: skillsEnabled).");
                return;
            }

            Mux.Core.Skills.Packaging.SkillPackInstaller installer = new Mux.Core.Skills.Packaging.SkillPackInstaller(_Context.SkillRuntime.SkillsDirectory, PackCatalog);
            List<string> lines = SkillPackPresenter.Execute(installer, argument, out bool changed);
            foreach (string line in lines)
            {
                _Shell.WriteNotice(line);
            }

            if (changed)
            {
                _Context.SkillRuntime.RequestRefresh();
            }
        }

        /// <summary>
        /// Opens the skill pack browser.
        /// </summary>
        internal void OpenPacksModal()
        {
            if (_Context.SkillRuntime == null)
            {
                _Shell.WriteNotice("Skills are disabled (settings.json: skillsEnabled).");
                return;
            }

            Mux.Core.Skills.Packaging.SkillPackInstaller installer = new Mux.Core.Skills.Packaging.SkillPackInstaller(_Context.SkillRuntime.SkillsDirectory, PackCatalog);
            if (installer.Catalog.Packs.Count == 0)
            {
                _Shell.WriteNotice("No skill packs are bundled with this build.");
                return;
            }

            List<string> options = new List<string>();
            foreach (Mux.Core.Skills.Packaging.SkillPack pack in installer.Catalog.Packs)
            {
                options.Add(pack.Id + "  " + installer.InstalledCount(pack.Id) + "/" + pack.Skills.Count + "  " + pack.Title);
            }

            WideSelectModal modal = WideSelectModal.Fit("Skill packs (installed/total)", options);
            _Shell.App.Modals.Push(modal);
            _ = ResolvePacksModalAsync(modal, installer);
        }

        #endregion

        #region Private-Methods

        private async Task ResolvePacksModalAsync(WideSelectModal modal, Mux.Core.Skills.Packaging.SkillPackInstaller installer)
        {
            object? result = await modal.Completion.ConfigureAwait(false);
            int index = result is int value ? value : -1;
            if (index >= 0 && index < installer.Catalog.Packs.Count)
            {
                OpenPackModal(installer, installer.Catalog.Packs[index]);
            }
        }

        private void OpenPackModal(Mux.Core.Skills.Packaging.SkillPackInstaller installer, Mux.Core.Skills.Packaging.SkillPack pack)
        {
            List<string> options = new List<string> { "↓ Install every skill in " + pack.Id, "✕ Remove this pack's installed skills" };
            foreach (Mux.Core.Skills.Packaging.BundledSkill skill in pack.Skills)
            {
                options.Add((installer.IsInstalled(pack.Id, skill.Id) ? "[x] " : "[ ] ") + skill.Id);
            }

            WideSelectModal modal = WideSelectModal.Fit(pack.Title + ": select a skill to install or remove it", options);
            _Shell.App.Modals.Push(modal);
            _ = ResolvePackModalAsync(modal, installer, pack);
        }

        private async Task ResolvePackModalAsync(WideSelectModal modal, Mux.Core.Skills.Packaging.SkillPackInstaller installer, Mux.Core.Skills.Packaging.SkillPack pack)
        {
            object? result = await modal.Completion.ConfigureAwait(false);
            int index = result is int value ? value : -1;
            if (index < 0)
            {
                return;
            }

            string argument;
            if (index == 0)
            {
                argument = "install " + pack.Id;
            }
            else if (index == 1)
            {
                argument = "remove " + pack.Id;
            }
            else if (index - 2 < pack.Skills.Count)
            {
                string skillId = pack.Skills[index - 2].Id;
                argument = (installer.IsInstalled(pack.Id, skillId) ? "remove " : "install ") + pack.Id + " " + skillId;
            }
            else
            {
                return;
            }

            HandlePacksArgument(argument);
            OpenPackModal(installer, pack);
        }

        #endregion
    }
}
