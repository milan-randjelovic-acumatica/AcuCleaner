namespace AcuCleaner.Shared
{
    /// <summary>
    /// Tracks the lazy loading of the items of a dropdown.
    /// </summary>
    internal sealed class DropdownLoadState
    {
        /// <summary>The items were loaded and do not have to be loaded again.</summary>
        public bool Loaded { get; set; }

        /// <summary>A load is in progress.</summary>
        public bool Loading { get; set; }

        /// <summary>The code is changing the dropdown, so its change events must be ignored.</summary>
        public bool Updating { get; set; }
    }
}
