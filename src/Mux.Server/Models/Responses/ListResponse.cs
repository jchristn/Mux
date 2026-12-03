namespace Mux.Server.Models
{
    using System.Collections.Generic;

    /// <summary>
    /// A list wrapper so array payloads are self-describing.
    /// </summary>
    /// <typeparam name="T">Item type.</typeparam>
    public class ListResponse<T>
    {
        /// <summary>The items.</summary>
        public List<T> Items { get; set; } = new List<T>();

        /// <summary>Item count.</summary>
        public int Count { get; set; } = 0;

        /// <summary>Wrap a list.</summary>
        /// <param name="items">Items.</param>
        public ListResponse(List<T> items)
        {
            Items = items ?? new List<T>();
            Count = Items.Count;
        }
    }
}
