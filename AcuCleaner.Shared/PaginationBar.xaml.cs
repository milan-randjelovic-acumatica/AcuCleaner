using System.Windows;
using System.Windows.Controls;

namespace AcuCleaner.Shared
{
    /// <summary>A footer with a page size selector and page navigation for client-side paging of a grid.</summary>
    public partial class PaginationBar : UserControl
    {
        private static readonly int[] PageSizes = { 10, 25, 50, 100 };

        private int _pageNumber = 1;
        private int _totalCount;
        private bool _initialized;

        /// <summary>Raised when the user changes the page or the page size.</summary>
        public event EventHandler? PageChanged;

        public int PageSize { get; private set; } = 25;

        /// <summary>The number of items before the first item of the current page.</summary>
        public int Skip => (_pageNumber - 1) * PageSize;

        private int PageCount => Math.Max(1, (int)Math.Ceiling(_totalCount / (double)PageSize));

        public PaginationBar()
        {
            InitializeComponent();

            foreach (var size in PageSizes)
                pageSizeComboBox.Items.Add(size);
            pageSizeComboBox.SelectedItem = PageSize;

            _initialized = true;
            UpdateState();
        }

        /// <summary>Sets the total item count. Keeps the current page when it still exists, otherwise moves to the last page.</summary>
        public void SetTotalCount(int totalCount, bool resetToFirstPage = false)
        {
            _totalCount = totalCount;
            _pageNumber = resetToFirstPage ? 1 : Math.Min(_pageNumber, PageCount);
            UpdateState();
        }

        private void UpdateState()
        {
            int pageCount = PageCount;
            int first = _totalCount == 0 ? 0 : Skip + 1;
            int last = Math.Min(Skip + PageSize, _totalCount);

            rangeLabel.Text = $"{first}-{last} of {_totalCount}";
            pageLabel.Text = $"Page {_pageNumber} of {pageCount}";

            firstButton.IsEnabled = previousButton.IsEnabled = _pageNumber > 1;
            nextButton.IsEnabled = lastButton.IsEnabled = _pageNumber < pageCount;
        }

        private void GoToPage(int pageNumber)
        {
            pageNumber = Math.Max(1, Math.Min(pageNumber, PageCount));
            if (pageNumber == _pageNumber)
                return;

            _pageNumber = pageNumber;
            UpdateState();
            PageChanged?.Invoke(this, EventArgs.Empty);
        }

        private void FirstButton_Click(object sender, RoutedEventArgs e) => GoToPage(1);

        private void PreviousButton_Click(object sender, RoutedEventArgs e) => GoToPage(_pageNumber - 1);

        private void NextButton_Click(object sender, RoutedEventArgs e) => GoToPage(_pageNumber + 1);

        private void LastButton_Click(object sender, RoutedEventArgs e) => GoToPage(PageCount);

        private void PageSizeComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!_initialized || pageSizeComboBox.SelectedItem is not int pageSize || pageSize == PageSize)
                return;

            // Keep the first visible item on the page after the size changes.
            int firstItem = Skip;
            PageSize = pageSize;
            _pageNumber = Math.Min(firstItem / PageSize + 1, PageCount);
            UpdateState();
            PageChanged?.Invoke(this, EventArgs.Empty);
        }
    }
}
