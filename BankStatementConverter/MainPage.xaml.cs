using System.Text;
using BankStatementConverter.Core;
using BankStatementConverter.Core.Export;
using BankStatementConverter.Core.Models;
using CommunityToolkit.Maui.Storage;

namespace BankStatementConverter
{
    /// <summary>
    /// Code-behind for the converter screen: pick PDF -> convert -> copy or save.
    ///
    /// The page is its own BindingContext, so MainPage.xaml can bind to the properties below
    /// (e.g. Text="{Binding StatusText}", IsVisible="{Binding HasResult}") without needing
    /// any specific x:Name elements. Buttons use the On...Clicked handlers, e.g.
    /// Button Text="Choose PDF" Clicked="OnPickClicked" 
    /// </summary>
    public partial class MainPage : ContentPage
    {
        private readonly StatementConverter _converter;
        private readonly IFileSaver _fileSaver;
        private ConversionResult? _result;

        public MainPage(StatementConverter converter, IFileSaver fileSaver)
        {
            InitializeComponent();
            _converter = converter;
            _fileSaver = fileSaver;
            BindingContext = this;
        }

        /// Values for the XAML to bind to 

        private bool _isConverting;
        /// <summary>True while a PDF is being read. Bind an ActivityIndicator's IsRunning to it.</summary>
        public bool IsConverting
        {
            get => _isConverting;
            private set { _isConverting = value; OnPropertyChanged(); }
        }

        private string _statusText = "Choose a CommBank, Westpac or NAB statement (PDF).";
        /// <summary>One-line status: row count and bank on success, or the error message.</summary>
        public string StatusText
        {
            get => _statusText;
            private set { _statusText = value; OnPropertyChanged(); }
        }

        private string _warningsText = "";
        /// <summary>Rows the backend wasn't sure about, one per line. Worth showing: they flag possible misreads.</summary>
        public string WarningsText
        {
            get => _warningsText;
            private set { _warningsText = value; OnPropertyChanged(); OnPropertyChanged(nameof(HasWarnings)); }
        }

        public bool HasWarnings => WarningsText.Length > 0;

        private IReadOnlyList<Transaction> _transactions = [];
        /// <summary>For a preview table, e.g. a CollectionView's ItemsSource.</summary>
        public IReadOnlyList<Transaction> Transactions
        {
            get => _transactions;
            private set { _transactions = value; OnPropertyChanged(); }
        }

        /// <summary>True once a statement has converted; use it to show the Copy / Save buttons.</summary>
        public bool HasResult => _result is not null;

        /// Button handlers 

        private async void OnPickClicked(object? sender, EventArgs e)
        {
            if (IsConverting) return;

            FileResult? file;
            try
            {
                file = await FilePicker.Default.PickAsync(new PickOptions
                {
                    PickerTitle = "Select a bank statement",
                    FileTypes = FilePickerFileType.Pdf,
                });
            }
            catch (Exception)
            {
                StatusText = "Couldn't open the file picker.";
                return;
            }
            if (file is null) return; // user cancelled

            await using var stream = await file.OpenReadAsync();
            await ConvertAsync(stream);
        }

        private async void OnCopyClicked(object? sender, EventArgs e)
        {
            if (_result is null) return;

            // Tab-separated, so pasting into Excel fills separate columns.
            await Clipboard.Default.SetTextAsync(CsvExporter.ToClipboardText(_result.Transactions));
            StatusText = $"Copied {_result.Transactions.Count} rows. Paste into Excel with Ctrl+V.";
        }

        private async void OnSaveClicked(object? sender, EventArgs e)
        {
            if (_result is null) return;

            var csv = CsvExporter.ToCsv(_result.Transactions);
            // UTF-8 with a byte-order mark so Excel shows characters like "é" correctly.
            using var stream = new MemoryStream(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(csv)).ToArray());
            var fileName = $"{_result.BankName}-statement-{DateTime.Today:yyyy-MM-dd}.csv";

            try
            {
                var saved = await _fileSaver.SaveAsync(fileName, stream);
                if (saved.IsSuccessful)
                {
                    StatusText = $"Saved to {saved.FilePath}";
                }
                else if (saved.Exception is not null and not OperationCanceledException)
                {
                    StatusText = "Couldn't save the file.";
                }
                // Otherwise the user cancelled the dialog: nothing to report.
            }
            catch (OperationCanceledException)
            {
            }
        }

        // ---- Conversion 

        /// <summary>
        /// Shared by the file picker and (later) drag-and-drop: anything that yields a PDF stream
        /// can call this.
        /// </summary>
        public async Task ConvertAsync(Stream pdf)
        {
            if (IsConverting) return;
            IsConverting = true;
            StatusText = "Converting...";
            try
            {
                SetResult(await _converter.ConvertAsync(pdf));
                StatusText = $"Converted {_result!.Transactions.Count} transactions from {_result.BankName}.";
            }
            catch (StatementConversionException ex)
            {
                SetResult(null);
                StatusText = ex.Message; // written for the user already
            }
            catch (Exception)
            {
                // Deliberately not logging details: they could include statement contents.
                SetResult(null);
                StatusText = "Something went wrong reading this statement.";
            }
            finally
            {
                IsConverting = false;
            }
        }

        private void SetResult(ConversionResult? result)
        {
            _result = result;
            Transactions = result?.Transactions ?? [];
            WarningsText = result is null ? "" : string.Join(Environment.NewLine, result.Warnings);
            OnPropertyChanged(nameof(HasResult));
        }
       
    }
}
