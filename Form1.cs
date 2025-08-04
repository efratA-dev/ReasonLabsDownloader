using Microsoft.VisualBasic.Devices; // For ComputerInfo (RAM check)
using Newtonsoft.Json; // For JSON parsing
using System;
using System.Collections.Generic;
using System.Diagnostics; // For Process.Start
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net; // For WebClient
using System.Windows.Forms;
using System.Threading.Tasks;


namespace ReasonLabsDownloader
{
    // --- Data Structures: These help us understand the JSON data ---
    public class Validators
    {
        public long? disk { get; set; } // '?' means it can be empty
        public string os { get; set; }
        public long? ram { get; set; }
    }

    public class ProductConfiguration
    {
        public string Title { get; set; }
        public string ImageURL { get; set; }
        public string FileURL { get; set; }
        public int Score { get; set; }
        public Validators Validators { get; set; } // This holds the requirements
    }

    // --- Main Window Code ---
    public partial class Form1 : Form
    {
        private List<ProductConfiguration> _allProducts; // All products from the website
        private List<ProductConfiguration> _compatibleProducts; // Products that work on this PC
        private int _currentIndex = 0; // Which compatible product we are currently showing
        private ProductConfiguration _currentDisplayedProduct; // The exact product shown on screen

        public Form1()
        {
            InitializeComponent(); // Don't delete this! It sets up your UI from the designer.
            this.Load += Form1_Load; // Tell the form to run Form1_Load when it opens
        }

        // Runs when the form first opens
        private async void Form1_Load(object sender, EventArgs e)
        {
            await LoadAndFilterProducts(); // Go get the product list
            MessageBox.Show("Form loaded!");

        }

        // Downloads product info from the internet and filters them
        private async Task LoadAndFilterProducts()
        {
            try
            {
                // Use WebClient to download the JSON text
                using (WebClient client = new WebClient())
                {
                    string jsonString = await client.DownloadStringTaskAsync("https://4qgz7zu7l5um367pzultcpbhmm0thhhg.lambda-url.us-west-2.on.aws/");
                    _allProducts = JsonConvert.DeserializeObject<List<ProductConfiguration>>(jsonString);

                    FilterAndSortProducts(); // Check which products are compatible
                    DisplayCurrentProduct(); // Show the best compatible product
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Failed to load products: {ex.Message}\nCheck your internet connection.", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                ClearUI(); // Clear the screen if something went wrong
            }
        }

        // Checks each product against your computer's specs
        private void FilterAndSortProducts()
        {
            _compatibleProducts = new List<ProductConfiguration>();
            if (_allProducts == null) return; // Nothing to filter if no products loaded

            foreach (var product in _allProducts)
            {
                if (IsProductCompatible(product)) // Check if this product works on your PC
                {
                    _compatibleProducts.Add(product);
                }
            }

            // Sort compatible products by Score, highest first
            _compatibleProducts = _compatibleProducts.OrderByDescending(p => p.Score).ToList();
            _currentIndex = 0; // Start from the first (best) compatible product
        }

        // Checks if a single product meets the computer's requirements
        private bool IsProductCompatible(ProductConfiguration product)
        {
            if (product.Validators == null) return true; // No requirements means it's compatible

            // Check RAM
            if (product.Validators.ram.HasValue && !SystemValidator.HasEnoughRam(product.Validators.ram.Value))
            {
                return false; // Not enough RAM
            }

            // Check OS Version
            if (!string.IsNullOrEmpty(product.Validators.os) && !SystemValidator.HasCompatibleOS(product.Validators.os))
            {
                return false; // OS version too old
            }

            // Check Disk Space (on C: drive)
            if (product.Validators.disk.HasValue && !SystemValidator.HasEnoughDiskSpace(product.Validators.disk.Value, "C"))
            {
                return false; // Not enough free disk space
            }

            return true; // All checks passed, product is compatible!
        }

        // Updates the UI (Label, PictureBox) with the current product's info
        private async void DisplayCurrentProduct()
        {
            if (_compatibleProducts != null && _compatibleProducts.Any())
            {
                _currentDisplayedProduct = _compatibleProducts[_currentIndex];
                lblTitle.Text = _currentDisplayedProduct.Title; // Set the title
                btnDownload.Enabled = true; // Enable the download button

                // Download and show the image
                try
                {
                    using (WebClient webClient = new WebClient())
                    {
                        byte[] imageBytes = await webClient.DownloadDataTaskAsync(new Uri(_currentDisplayedProduct.ImageURL));
                        using (MemoryStream ms = new MemoryStream(imageBytes))
                        {
                            pbImage.Image = Image.FromStream(ms); // Set the image
                        }
                    }
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"Failed to load image: {ex.Message}", "Image Error", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    pbImage.Image = null; // Clear image if it failed
                }
            }
            else
            {
                ClearUI(); // No compatible products found
                MessageBox.Show("No compatible products found or loaded.", "Information", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        // Clears the UI elements
        private void ClearUI()
        {
            lblTitle.Text = "No product available";
            pbImage.Image = null;
            btnDownload.Enabled = false;
            pbDownload.Value = 0; // Reset progress bar
            _currentDisplayedProduct = null;
        }

        // --- Event Handlers (What happens when buttons are clicked) ---

        // When the "Download" button is clicked
        private async void btnDownload_Click(object sender, EventArgs e)
        {
            if (_currentDisplayedProduct == null)
            {
                MessageBox.Show("No product selected to download.", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            await DownloadFileAsync(_currentDisplayedProduct.FileURL, _currentDisplayedProduct.Title);
        }

        // When the "Refresh" button is clicked
        private void btnRefresh_Click(object sender, EventArgs e)
        {
            if (_compatibleProducts != null && _compatibleProducts.Any())
            {
                // Move to the next product in the list (loop back to start if at the end)
                _currentIndex = (_currentIndex + 1) % _compatibleProducts.Count;
                DisplayCurrentProduct();
            }
            else
            {
                MessageBox.Show("No more products to refresh.", "Information", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        // --- File Download and Management ---

        // Downloads the file
        private async Task DownloadFileAsync(string fileUrl, string title)
        {
            string tempPath = Path.GetTempPath(); // Get Windows temporary folder path
            string fileName = Path.GetFileName(fileUrl); // Get the file name from the URL
            string fullPath = Path.Combine(tempPath, fileName); // Combine to get full path to save

            // Check if this file was already downloaded
            if (HasFileBeenDownloaded(fileName))
            {
                MessageBox.Show($"The file '{title}' has already been downloaded to this PC.", "Already Downloaded", MessageBoxButtons.OK, MessageBoxIcon.Information);
               // ExecuteFileAndOpenFolder(fullPath); // Just open it if already there
                return;
            }

            try
            {
                using (WebClient client = new WebClient())
                {
                    // Update progress bar as download happens
                    client.DownloadProgressChanged += (s, e) =>
                    {
                        // Because UI updates must be on the main thread
                        this.Invoke((MethodInvoker)delegate {
                            pbDownload.Value = e.ProgressPercentage;
                        });
                    };

                    // What to do when download is finished
                    client.DownloadFileCompleted += (s, e) =>
                    {
                        this.Invoke((MethodInvoker)delegate {
                            if (e.Cancelled)
                            {
                                MessageBox.Show("Download cancelled.", "Download", MessageBoxButtons.OK, MessageBoxIcon.Information);
                            }
                            else if (e.Error != null)
                            {
                                MessageBox.Show($"Download error: {e.Error.Message}", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                            }
                            else
                            {
                                MessageBox.Show($"'{title}' downloaded successfully to {fullPath}", "Download Complete", MessageBoxButtons.OK, MessageBoxIcon.Information);
                                RecordDownloadedFile(fileName); // Save that we downloaded this file
                                ExecuteFileAndOpenFolder(fullPath); // Run the file and open its folder
                            }
                            pbDownload.Value = 0; // Reset progress bar
                            btnDownload.Enabled = true; // Re-enable download button
                        });
                    };

                    btnDownload.Enabled = false; // Disable button while downloading
                    await client.DownloadFileTaskAsync(new Uri(fileUrl), fullPath);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Failed to initiate download for '{title}': {ex.Message}", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                btnDownload.Enabled = true; // Re-enable button on error
            }
        }

        // Runs the downloaded file and opens its folder
        private void ExecuteFileAndOpenFolder(string filePath)
        {
            try
            {
                Process.Start(filePath); // Run the file
                string directory = Path.GetDirectoryName(filePath);
                Process.Start("explorer.exe", directory); // Open the folder
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Failed to execute file or open folder: {ex.Message}", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        // --- Download History Tracking ---

        // Gets the path to our history file
        private string GetHistoryFilePath()
        {
            string appDataPath = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string appFolder = Path.Combine(appDataPath, "ReasonLabsDownloader"); // A specific folder for our app
            if (!Directory.Exists(appFolder))
            {
                Directory.CreateDirectory(appFolder); // Create it if it doesn't exist
            }
            return Path.Combine(appFolder, "download_history.txt");
        }

        // Checks if a file name is in our history
        private bool HasFileBeenDownloaded(string fileName)
        {
            string historyFilePath = GetHistoryFilePath();
            if (File.Exists(historyFilePath))
            {
                string[] downloadedFiles = File.ReadAllLines(historyFilePath);
                return downloadedFiles.Contains(fileName);
            }
            return false;
        }

        // Adds a file name to our history
        private void RecordDownloadedFile(string fileName)
        {
            string historyFilePath = GetHistoryFilePath();
            File.AppendAllText(historyFilePath, fileName + Environment.NewLine); // Add with a new line
        }
    }

    // --- System Validator Class: Checks computer specs (put this OUTSIDE the 'Form1' class) ---
    public static class SystemValidator
    {
        // Checks available RAM (requires Microsoft.VisualBasic reference)
        public static bool HasEnoughRam(long requiredRamMB)
        {
            try
            {
                ComputerInfo ci = new ComputerInfo();
                ulong availablePhysicalMemoryBytes = ci.AvailablePhysicalMemory;
                ulong requiredRamBytes = (ulong)requiredRamMB * 1024 * 1024; // Convert MB to Bytes
                return availablePhysicalMemoryBytes >= requiredRamBytes;
            }
            catch { return false; } // Return false if an error occurs (e.g., cannot get info)
        }

        // Checks Windows OS version
        public static bool HasCompatibleOS(string minOsVersion)
        {
            try
            {
                Version currentOsVersion = Environment.OSVersion.Version;
                Version requiredOsVersion = new Version(minOsVersion);
                return currentOsVersion >= requiredOsVersion; // Is current OS version equal or newer than required?
            }
            catch { return false; } // Return false if version string is bad or other error
        }

        // Checks available disk space on a specific drive (e.g., "C")
        public static bool HasEnoughDiskSpace(long requiredDiskSpaceMB, string driveLetter)
        {
            try
            {
                DriveInfo drive = new DriveInfo(driveLetter + ":"); // e.g., "C:"
                if (drive.IsReady) // Check if the drive is accessible
                {
                    long requiredDiskSpaceBytes = requiredDiskSpaceMB * 1024 * 1024; // Convert MB to Bytes
                    return drive.AvailableFreeSpace >= requiredDiskSpaceBytes;
                }
            }
            catch { } // Ignore errors if drive not found/ready
            return false;
        }
    }
}