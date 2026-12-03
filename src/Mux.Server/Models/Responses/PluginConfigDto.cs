namespace Mux.Server.Models
{
    using System.Collections.Generic;

    /// <summary>The plugin configuration (hooks + custom commands) projected for editing.</summary>
    public sealed class PluginConfigDto
    {
        /// <summary>Event hooks.</summary>
        public List<HookDto> Hooks { get; set; } = new List<HookDto>();

        /// <summary>Custom commands.</summary>
        public List<CustomCommandDto> Commands { get; set; } = new List<CustomCommandDto>();
    }
}
