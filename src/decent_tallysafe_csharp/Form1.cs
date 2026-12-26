using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO.Ports;
using System.Numerics;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace decent_tallysafe_csharp
{
    public partial class Form1 : Form
    {
        private readonly TallySafeSerialClient _client = new();

        // Top Connection Bar
        private ComboBox _cmbTransport = null!;
        private ComboBox _cmbPorts = null!;
        private ComboBox _cmbBaud = null!;
        private Button _btnRefresh = null!;
        private Button _btnConnect = null!;
        private Button _btnPing = null!;
        private Button _btnHuid = null!;
        private NumericUpDown _numAccount = null!;
        private Label _lblStatus = null!;

        // Top Exchange Box & Cached Quotes
        private TabControl _tabs = null!;
        private ComboBox _cmbExchange = null!;
        private Button _btnRefreshRate = null!;
        private Label _lblSolRateInfo = null!;
        private readonly Dictionary<string, CoinExchangeQuote> _cachedQuotes = new(StringComparer.OrdinalIgnoreCase);

        // Tab 1: EVM Controls
        private ComboBox _cmbEvmCoin = null!;
        private ComboBox _cmbEvmNetwork = null!;
        private TextBox _txtEvmChainId = null!;
        private TextBox _txtEvmNonce = null!;
        private Button _btnEvmReadAddr = null!;
        private Button _btnEvmFetchInfo = null!;
        private TextBox _txtEvmMyAddr = null!;
        private Label _lblEvmMyBal = null!;
        private TextBox _txtEvmTo = null!;
        private TextBox _txtEvmValueEth = null!;
        private TextBox _txtEvmMaxFeeGwei = null!;
        private TextBox _txtEvmMaxPrioGwei = null!;
        private TextBox _txtEvmGasLimit = null!;
        private Button _btnEvmSign = null!;

        // Tab 2: UTXO Controls
        private ComboBox _cmbUtxoCoin = null!;
        private ComboBox _cmbUtxoNetwork = null!;
        private Button _btnUtxoReadAddr = null!;
        private Button _btnUtxoFetchInfo = null!;
        private TextBox _txtUtxoMyAddr = null!;
        private Label _lblUtxoMyBal = null!;

        private ComboBox _cmbUtxoIn1 = null!;
        private ComboBox _cmbUtxoIn2 = null!;
        private ComboBox _cmbUtxoIn3 = null!;
        private List<UtxoItemInfo> _fetchedUtxos = new();
        private bool _suppressUtxoComboEvents = false;

        private TextBox _txtUtxoTo = null!;
        private TextBox _txtUtxoOutSat = null!;
        private TextBox _txtUtxoFeeSat = null!;
        private Button _btnUtxoSign = null!;

        // Tab 3: GPP Controls
        private ComboBox _cmbGppCoin = null!;
        private ComboBox _cmbGppNetwork = null!;
        private Button _btnGppReadAddr = null!;
        private Button _btnGppFetchInfo = null!;
        private TextBox _txtGppMyAddr = null!;
        private Label _lblGppMyBal = null!;
        private ComboBox _cmbGppGraphFrom = null!;
        private ComboBox _cmbGppGraphTo = null!;
        private TextBox _txtGppWalletTo = null!;
        private TextBox _txtGppAmount = null!;
        private TextBox _txtGppOrderId = null!;
        private Button _btnGppSign = null!;

        // Tab 4: SOL Controls
        private ComboBox _cmbSolCoin = null!;
        private ComboBox _cmbSolNetwork = null!;
        private Button _btnSolReadAddr = null!;
        private Button _btnSolFetchInfo = null!;
        private TextBox _txtSolMyAddr = null!;
        private Label _lblSolMyBal = null!;
        private TextBox _txtSolTo = null!;
        private TextBox _txtSolAmount = null!;
        private TextBox _txtSolFeeLamports = null!;
        private TextBox _txtSolBlockhash = null!;
        private Label _lblSolDualSummary = null!;
        private Button _btnSolSign = null!;
        private Button _btnSolBroadcast = null!;
        private string? _lastSolRawTxBase64;

        // Tab 5: ZKL (AZM - nnmod251) Controls
        private ComboBox _cmbZklCoin = null!;
        private ComboBox _cmbZklNetwork = null!;
        private NumericUpDown _numZklSession = null!;
        private Button _btnZklReadLock = null!;
        private Button _btnZklFetchInfo = null!;
        private TextBox _txtZklMyLock = null!;
        private Label _lblZklMyBal = null!;
        private TextBox _txtZklTo = null!;
        private TextBox _txtZklAmount = null!;
        private Label _lblZklDualSummary = null!;
        private Button _btnZklSign = null!;

        // Tab 6: Free Sign Controls (Offline XML Attestation)
        private ComboBox _cmbGenCurve = null!;
        private ComboBox _cmbGenNetwork = null!;
        private Button _btnGenReadPub = null!;
        private Button _btnGenFetchInfo = null!;
        private TextBox _txtGenPubKey = null!;
        private Label _lblGenInfo = null!;
        private TextBox _txtGenInput = null!;
        private TextBox _txtGenTimestamp = null!;
        private Button _btnGenStampNow = null!;
        private TextBox _txtGenSha256 = null!;
        private CheckBox _chkGenSha256Only = null!;
        private Button _btnGenSign = null!;
        private Button _btnGenExportXml = null!;
        private SignedResultGeneral? _lastGenSigned;

        // Tab 7: Free Verify Controls (Offline XML Import + OLED Check)
        private ComboBox _cmbVerCurve = null!;
        private ComboBox _cmbVerNetwork = null!;
        private Button _btnVerImportXml = null!;
        private TextBox _txtVerPubKey = null!;
        private TextBox _txtVerTimestamp = null!;
        private TextBox _txtVerInput = null!;
        private TextBox _txtVerSha256 = null!;
        private TextBox _txtVerSigB64 = null!;
        private CheckBox _chkVerSha256Only = null!;
        private Button _btnVerExecute = null!;


        // Live dual-unit preview labels & pre-broadcast verification state
        private Label _lblEvmDualSummary = null!;
        private Label _lblUtxoDualSummary = null!;
        private string? _lastEvmVerifySummary;
        private string? _lastUtxoVerifySummary;

        // Fee-related payloads
        private ComboBox _cmbEvmFeeTier = null!;
        private EvmFeeRatesGwei? _lastEvmFees;

        private ComboBox _cmbUtxoFeeTier = null!;
        private Label _lblUtxoFeeInfo = null!;
        private UtxoFeeRatesSatPerVB? _lastUtxoFees;

        // Broadcast buttons & cached signed payloads
        private Button _btnEvmBroadcast = null!;
        private Button _btnUtxoBroadcast = null!;
        private Button _btnGppBroadcast = null!;

        private string? _lastEvmRawTxHex;
        private string? _lastUtxoRawTxHex;
        private string? _lastGppOrderCsv;

        // Bottom Console & Output Box
        private TextBox _txtOutput = null!;
        private Button _btnClearLog = null!;
        private Button _btnCopyLog = null!;


        public Form1()
        {
            Text = "Decent TallySafe — Hardware Wallet Protocol Testbench";
            Size = new Size(920, 840);
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Segoe UI", 9.5f);

            BuildUi();
            WireEvents();
            RefreshComPorts();
        }
        private sealed class UtxoComboChoice
        {
            public UtxoItemInfo? Item { get; init; }
            public override string ToString()
            {
                if (Item == null) return "(None)";
                string status = Item.Confirmed ? "Confirmed" : "Mempool";
                return $"{Item.ValueSat,10} sat  |  {Item.TxId}:{Item.Vout}  [{status}]";
            }
        }

        private void BuildUi()
        {
            Size = new Size(1036, 790);

            // 1A. Top Device Connection GroupBox (Left: 560px)
            GroupBox grpConn = new()
            {
                Text = "TallySafe Device Connection (Custom HID / Serial COM)",
                Location = new Point(12, 10),
                Size = new Size(560, 65)
            };

            _cmbTransport = new() { Location = new Point(10, 24), Width = 90, DropDownStyle = ComboBoxStyle.DropDownList };
            _cmbTransport.Items.AddRange(new object[] { "HID", "COM Port" });
            _cmbTransport.SelectedIndex = 0;

            _cmbPorts = new() { Location = new Point(106, 24), Width = 78, DropDownStyle = ComboBoxStyle.DropDownList };

            _cmbBaud = new() { Location = new Point(190, 24), Width = 72, DropDownStyle = ComboBoxStyle.DropDownList, Enabled = false };
            _cmbBaud.Items.AddRange(new object[] { "115200", "9600" });
            _cmbBaud.SelectedIndex = 0;

            _btnRefresh = new() { Text = "Refresh", Location = new Point(268, 23), Size = new Size(72, 27) };
            _btnConnect = new() { Text = "Connect", Location = new Point(345, 23), Size = new Size(76, 27) };
            _btnPing = new() { Text = "Ping#", Location = new Point(426, 23), Size = new Size(58, 27), Enabled = false };
            _btnHuid = new() { Text = "HUID#", Location = new Point(488, 23), Size = new Size(62, 27), Enabled = false };

            grpConn.Controls.AddRange(new Control[]
            {
                _cmbTransport, _cmbPorts, _cmbBaud,
                _btnRefresh, _btnConnect, _btnPing, _btnHuid
            });
            Controls.Add(grpConn);

            // 1B. Separate Wallet Account GroupBox (Middle: 138px)
            GroupBox grpAcct = new()
            {
                Text = "Wallet Account",
                Location = new Point(580, 10),
                Size = new Size(138, 65)
            };

            grpAcct.Controls.Add(new Label { Text = "Acct #:", Location = new Point(12, 28), AutoSize = true });
            _numAccount = new()
            {
                Location = new Point(62, 25),
                Width = 64,
                Minimum = 0,
                Maximum = 999999,
                Value = 0
            };
            grpAcct.Controls.Add(_numAccount);
            Controls.Add(grpAcct);

            // 1C. Separate Exchange Rate GroupBox (Right: 282px)
            GroupBox grpExch = new()
            {
                Text = "Exchange Rate",
                Location = new Point(726, 10),
                Size = new Size(282, 65)
            };

            grpExch.Controls.Add(new Label { Text = "Src:", Location = new Point(10, 28), AutoSize = true });
            _cmbExchange = new()
            {
                Location = new Point(44, 24),
                Width = 152,
                DropDownStyle = ComboBoxStyle.DropDownList
            };
            _cmbExchange.Items.AddRange(new object[]
            {
                "Auto",
                "MEXC",
                "Kraken",
                "CoinPaprika",
                "Binance !",
                "KuCoin !",
                "CryptoCompare !"
            });
            _cmbExchange.SelectedIndex = 0;

            _btnRefreshRate = new()
            {
                Text = "Fetch",
                Location = new Point(202, 23),
                Size = new Size(68, 27)
            };
            grpExch.Controls.AddRange(new Control[] { _cmbExchange, _btnRefreshRate });
            Controls.Add(grpExch);

            // 2. Main 5-Family TabControl (996px wide)
            _tabs = new()
            {
                Location = new Point(12, 85),
                Size = new Size(996, 462)
            };

            TabPage tabUtxo = new("Family 1: UTXO (BTC)");
            TabPage tabEvm = new("Family 2: EVM (ETH)");
            TabPage tabSol = new("Family 3: SOL (SOL");
            TabPage tabZkl = new("Family 4: ZKL (AZM)");
            TabPage tabGpp = new("Family 5: GPP (GPP)");
            TabPage tabSign = new("Free Sign");
            TabPage tabVerify = new("Free Verify");

            BuildUtxoTab(tabUtxo);
            BuildEvmTab(tabEvm);
            BuildSolTab(tabSol);
            BuildZklTab(tabZkl);
            BuildGppTab(tabGpp);
            BuildSignTab(tabSign);
            BuildVerifyTab(tabVerify);

            _tabs.TabPages.AddRange(new[] { tabUtxo, tabEvm, tabSol, tabZkl, tabGpp, tabSign, tabVerify });

            Controls.Add(_tabs);

            // 3. Bottom Reconstruction & Serial Console GroupBox (996px wide)
            GroupBox grpOut = new()
            {
                Text = "Protocol Log, Verification & Broadcast-Ready Raw Transaction",
                Location = new Point(12, 555),
                Size = new Size(996, 180)
            };

            _txtOutput = new()
            {
                Location = new Point(12, 22),
                Size = new Size(970, 118),
                Multiline = true,
                ScrollBars = ScrollBars.Both,
                WordWrap = false,
                ReadOnly = true,
                Font = new Font("Consolas", 9.5f),
                BackColor = Color.FromArgb(24, 24, 28),
                ForeColor = Color.LightGreen
            };

            _btnCopyLog = new() { Text = "Copy Console", Location = new Point(750, 146), Size = new Size(112, 27) };
            _btnClearLog = new() { Text = "Clear Console", Location = new Point(870, 146), Size = new Size(112, 27) };

            grpOut.Controls.AddRange(new Control[] { _txtOutput, _btnCopyLog, _btnClearLog });
            Controls.Add(grpOut);

            ClientSize = new Size(1020, 745);
        }

        private static GroupBox CreateMyWalletGroupBox(
            out Button btnRead,
            out Button btnFetch,
            out TextBox txtAddr,
            out Label lblBal,
            string addrLabel = "My Address:",
            string readBtnText = "Read My Address",
            ComboBox? cmbGraphFrom = null)
        {
            bool hasGraph = cmbGraphFrom != null;
            int yOffset = hasGraph ? 34 : 0;

            GroupBox grpWallet = new()
            {
                Text = "2. My Wallet Info",
                Location = new Point(12, 82),
                Size = new Size(960, 98 + yOffset)
            };

            if (cmbGraphFrom != null)
            {
                grpWallet.Controls.Add(new Label { Text = "Graph From:", Location = new Point(15, 28), AutoSize = true });
                cmbGraphFrom.Location = new Point(105, 24);
                cmbGraphFrom.Width = 340;
                cmbGraphFrom.DropDownStyle = ComboBoxStyle.DropDown;
                grpWallet.Controls.Add(cmbGraphFrom);
            }

            grpWallet.Controls.Add(new Label { Text = addrLabel, Location = new Point(15, 29 + yOffset), AutoSize = true });
            txtAddr = new()
            {
                Location = new Point(105, 25 + yOffset),
                Width = 835,
                ReadOnly = false,
                Font = new Font("Consolas", 9.5f)
            };

            btnRead = new() { Text = readBtnText, Location = new Point(15, 58 + yOffset), Size = new Size(155, 29), Enabled = false };
            btnFetch = new() { Text = "Fetch Account Info", Location = new Point(180, 58 + yOffset), Size = new Size(155, 29), Enabled = true };

            lblBal = new()
            {
                Text = "Balance: -",
                Location = new Point(355, 64 + yOffset),
                AutoSize = true,
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
                ForeColor = Color.DarkBlue
            };

            grpWallet.Controls.AddRange(new Control[] { txtAddr, btnRead, btnFetch, lblBal });
            return grpWallet;
        }

        private static void ApplyEnvironmentTint(Control ctrl, bool isTestnet)
        {
            // Richer Warm Yellow (#FFF099) for Testnet | Richer Mint Green (#C8F7D2) for Mainnet
            ctrl.BackColor = isTestnet
                ? Color.FromArgb(255, 240, 153)
                : Color.FromArgb(200, 247, 210);
            ctrl.Invalidate();
        }

        private static void SetupEnvironmentComboBox(ComboBox cmb)
        {
            cmb.DrawMode = DrawMode.OwnerDrawFixed;
            cmb.DrawItem += (sender, e) =>
            {
                if (e.Index < 0 || sender is not ComboBox box) return;

                bool isClosedSurface = (e.State & DrawItemState.ComboBoxEdit) == DrawItemState.ComboBoxEdit;
                bool isSelected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;

                Color bg = isClosedSurface
                    ? box.BackColor
                    : (isSelected ? SystemColors.Highlight : Color.White);

                Color fg = isClosedSurface
                    ? Color.Black
                    : (isSelected ? SystemColors.HighlightText : Color.Black);

                using SolidBrush bgBrush = new(bg);
                using SolidBrush fgBrush = new(fg);

                e.Graphics.FillRectangle(bgBrush, e.Bounds);
                string text = box.Items[e.Index]?.ToString() ?? string.Empty;
                e.Graphics.DrawString(text, e.Font ?? box.Font, fgBrush, e.Bounds.X + 3, e.Bounds.Y + 2);
            };
        }


        private static void NotifyTestnetSwitch(string tabName, string coin)
        {
            MessageBox.Show(
                $"Switched {tabName} ({coin.ToUpperInvariant()}) to TESTNET mode.\n\n" +
                "Verify that your recipient address and faucet funds belong to Testnet before signing.",
                $"{tabName} — Testnet Mode Active",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
        }

        private static void UpdateBroadcastButtonVisual(Button btn, bool hasSignedTx, bool isTestnet)
        {
            btn.Enabled = hasSignedTx;
            if (!hasSignedTx)
            {
                btn.UseVisualStyleBackColor = true; // Standard disabled gray
                btn.BackColor = SystemColors.Control;
            }
            else
            {
                btn.UseVisualStyleBackColor = false;
                btn.BackColor = isTestnet
                    ? Color.FromArgb(255, 240, 153) // Matching Testnet Yellow
                    : Color.FromArgb(200, 247, 210); // Matching Mainnet Green
            }
        }

        private void PopulateUtxoDropdowns(IReadOnlyList<UtxoItemInfo> utxos)
        {
            _suppressUtxoComboEvents = true;
            try
            {
                _fetchedUtxos = new List<UtxoItemInfo>(utxos);
                ComboBox[] boxes = { _cmbUtxoIn1, _cmbUtxoIn2, _cmbUtxoIn3 };

                foreach (var box in boxes)
                {
                    box.Items.Clear();
                    box.Items.Add(new UtxoComboChoice { Item = null }); // Index 0 = (None)
                    foreach (var u in utxos)
                    {
                        box.Items.Add(new UtxoComboChoice { Item = u });
                    }
                    box.SelectedIndex = 0;
                }

                // Auto-select the largest UTXO in Input 1 by default if available
                if (utxos.Count > 0)
                {
                    _cmbUtxoIn1.SelectedIndex = 1;
                }
            }
            finally
            {
                _suppressUtxoComboEvents = false;
            }
        }
        private void OnUtxoDropdownChanged(ComboBox changedBox)
        {
            if (_suppressUtxoComboEvents) return;
            _suppressUtxoComboEvents = true;
            try
            {
                if (changedBox.SelectedItem is UtxoComboChoice picked && picked.Item != null)
                {
                    ComboBox[] boxes = { _cmbUtxoIn1, _cmbUtxoIn2, _cmbUtxoIn3 };
                    foreach (var other in boxes)
                    {
                        if (!ReferenceEquals(other, changedBox) &&
                            other.SelectedItem is UtxoComboChoice otherChoice &&
                            otherChoice.Item != null &&
                            otherChoice.Item.TxId == picked.Item.TxId &&
                            otherChoice.Item.Vout == picked.Item.Vout)
                        {
                            other.SelectedIndex = 0; // Reset duplicate slot to (None)
                        }
                    }
                }
            }
            finally
            {
                _suppressUtxoComboEvents = false;
            }

            RecalculateUtxoFeeBox();
        }
        private List<UtxoItemInfo> GetSelectedUtxos()
        {
            List<UtxoItemInfo> selected = new();
            ComboBox[] boxes = { _cmbUtxoIn1, _cmbUtxoIn2, _cmbUtxoIn3 };
            foreach (var box in boxes)
            {
                if (box.SelectedItem is UtxoComboChoice choice && choice.Item != null)
                {
                    selected.Add(choice.Item);
                }
            }
            return selected;
        }


        private void BuildEvmTab(TabPage tab)
        {
            GroupBox grpNet = new() { Text = "1. Network & Chain Selection", Location = new Point(12, 10), Size = new Size(845, 65) };
            grpNet.Controls.Add(new Label { Text = "Coin:", Location = new Point(15, 28), AutoSize = true });
            _cmbEvmCoin = new() { Location = new Point(60, 24), Width = 100, DropDownStyle = ComboBoxStyle.DropDownList };
            _cmbEvmCoin.Items.AddRange(new object[] { "eth", "bnb", "etc" });
            _cmbEvmCoin.SelectedIndex = 0;

            grpNet.Controls.Add(new Label { Text = "Environment:", Location = new Point(180, 28), AutoSize = true });
            _cmbEvmNetwork = new() { Location = new Point(268, 24), Width = 140, DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat };

            _cmbEvmNetwork.Items.AddRange(new object[] { "Mainnet", "Testnet" });
            _cmbEvmNetwork.SelectedIndex = 0; // Mainnet

            grpNet.Controls.Add(new Label { Text = "Chain ID:", Location = new Point(430, 28), AutoSize = true });
            _txtEvmChainId = new() { Text = "11155111", Location = new Point(495, 25), Width = 100 };

            grpNet.Controls.Add(new Label { Text = "Nonce:", Location = new Point(620, 28), AutoSize = true });
            _txtEvmNonce = new() { Text = "0", Location = new Point(670, 25), Width = 80 };

            grpNet.Controls.AddRange(new Control[] { _cmbEvmCoin, _cmbEvmNetwork, _txtEvmChainId, _txtEvmNonce });

            GroupBox grpWallet = CreateMyWalletGroupBox(out _btnEvmReadAddr, out _btnEvmFetchInfo, out _txtEvmMyAddr, out _lblEvmMyBal);

            GroupBox grpParams = new() { Text = "3. EIP-1559 / EIP-155 Transaction Parameters", Location = new Point(12, 188), Size = new Size(845, 190) };
            grpParams.Controls.Add(new Label { Text = "To Address (0x):", Location = new Point(15, 30), AutoSize = true });
            _txtEvmTo = new() { PlaceholderText = "0x...", Location = new Point(135, 27), Width = 360 };

            grpParams.Controls.Add(new Label { Text = "Amount (Native):", Location = new Point(520, 30), AutoSize = true });
            _txtEvmValueEth = new() { Text = "0.01", Location = new Point(635, 27), Width = 115 };

            grpParams.Controls.Add(new Label { Text = "Fee Speed:", Location = new Point(765, 30), AutoSize = true });
            _cmbEvmFeeTier = new() { Location = new Point(765, 50), Width = 68, DropDownStyle = ComboBoxStyle.DropDownList };
            _cmbEvmFeeTier.Items.AddRange(new object[] { "Eco", "Std", "Fast" });
            _cmbEvmFeeTier.SelectedIndex = 1;

            grpParams.Controls.Add(new Label { Text = "Max Fee (Gwei):", Location = new Point(15, 70), AutoSize = true });
            _txtEvmMaxFeeGwei = new() { Text = "20", Location = new Point(135, 67), Width = 100 };

            grpParams.Controls.Add(new Label { Text = "Priority Fee (Gwei):", Location = new Point(265, 70), AutoSize = true });
            _txtEvmMaxPrioGwei = new() { Text = "1", Location = new Point(390, 67), Width = 105 };

            grpParams.Controls.Add(new Label { Text = "Gas Limit:", Location = new Point(520, 70), AutoSize = true });
            _txtEvmGasLimit = new() { Text = "21000", Location = new Point(635, 67), Width = 115 };

            // Dual coin-fraction + wei/Gwei live preview row
            _lblEvmDualSummary = new()
            {
                Text = "OLED Preview -> Amt: 0.01000000 ETH | Max Fee: 0.00042000 ETH (420,000 Gwei)",
                Location = new Point(15, 106),
                AutoSize = true,
                Font = new Font("Consolas", 9f, FontStyle.Bold),
                ForeColor = Color.DarkSlateBlue
            };

            _btnEvmSign = new() { Text = "Sign & Reconstruct EVM Raw Tx", Location = new Point(15, 140), Size = new Size(260, 32), Enabled = false };
            _btnEvmBroadcast = new() { Text = "Broadcast EVM Raw Tx", Location = new Point(285, 140), Size = new Size(210, 32), Enabled = false };

            grpParams.Controls.AddRange(new Control[]
            {
                _txtEvmTo, _txtEvmValueEth, _cmbEvmFeeTier,
                _txtEvmMaxFeeGwei, _txtEvmMaxPrioGwei, _txtEvmGasLimit,
                _lblEvmDualSummary, _btnEvmSign, _btnEvmBroadcast
            });
            tab.Controls.AddRange(new Control[] { grpNet, grpWallet, grpParams });
        }
        private void BuildUtxoTab(TabPage tab)
        {
            GroupBox grpNet = new() { Text = "1. UTXO Chain & Environment (Native SegWit P2WPKH)", Location = new Point(12, 10), Size = new Size(845, 65) };
            grpNet.Controls.Add(new Label { Text = "Coin:", Location = new Point(15, 28), AutoSize = true });
            _cmbUtxoCoin = new() { Location = new Point(60, 24), Width = 100, DropDownStyle = ComboBoxStyle.DropDownList };
            _cmbUtxoCoin.Items.AddRange(new object[] { "btc", "ltc" });
            _cmbUtxoCoin.SelectedIndex = 0;

            grpNet.Controls.Add(new Label { Text = "Environment:", Location = new Point(185, 28), AutoSize = true });
            _cmbUtxoNetwork = new() { Location = new Point(275, 24), Width = 150, DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat };
            _cmbUtxoNetwork.Items.AddRange(new object[] { "Mainnet", "Testnet" });
            _cmbUtxoNetwork.SelectedIndex = 0; // Mainnet

            grpNet.Controls.Add(new Label { Text = "Note: Select 1–3 UTXOs; Self-change >= 546 sat is auto-derived.", Location = new Point(445, 28), AutoSize = true, ForeColor = Color.DimGray });
            grpNet.Controls.AddRange(new Control[] { _cmbUtxoCoin, _cmbUtxoNetwork });

            GroupBox grpWallet = CreateMyWalletGroupBox(out _btnUtxoReadAddr, out _btnUtxoFetchInfo, out _txtUtxoMyAddr, out _lblUtxoMyBal);

            GroupBox grpParams = new() { Text = "3. BIP-143 UTXO Selection (Up to 3) & Recipient Parameters", Location = new Point(12, 188), Size = new Size(845, 240) };

            // Row 1: Input 1 (full width)
            grpParams.Controls.Add(new Label { Text = "Input 1:", Location = new Point(15, 26), AutoSize = true });
            _cmbUtxoIn1 = new() { Location = new Point(95, 22), Width = 735, DropDownStyle = ComboBoxStyle.DropDownList, Font = new Font("Consolas", 9f) };

            // Row 2: Input 2 (full width)
            grpParams.Controls.Add(new Label { Text = "Input 2:", Location = new Point(15, 58), AutoSize = true });
            _cmbUtxoIn2 = new() { Location = new Point(95, 54), Width = 735, DropDownStyle = ComboBoxStyle.DropDownList, Font = new Font("Consolas", 9f) };

            // Row 3: Input 3 (full width)
            grpParams.Controls.Add(new Label { Text = "Input 3:", Location = new Point(15, 90), AutoSize = true });
            _cmbUtxoIn3 = new() { Location = new Point(95, 86), Width = 735, DropDownStyle = ComboBoxStyle.DropDownList, Font = new Font("Consolas", 9f) };

            PopulateUtxoDropdowns(Array.Empty<UtxoItemInfo>());

            // Row 4: Recipient, Send (Coin), Fee (Coin)
            grpParams.Controls.Add(new Label { Text = "To Address:", Location = new Point(15, 126), AutoSize = true });
            _txtUtxoTo = new() { PlaceholderText = "bc1q... / tb1q... / ltc1q...", Location = new Point(95, 123), Width = 370, Font = new Font("Consolas", 9f) };

            grpParams.Controls.Add(new Label { Text = "Send (Coin):", Location = new Point(475, 126), AutoSize = true });
            _txtUtxoOutSat = new() { Text = "0.00030000", Location = new Point(555, 123), Width = 100 };

            grpParams.Controls.Add(new Label { Text = "Fee (Coin):", Location = new Point(665, 126), AutoSize = true });
            _txtUtxoFeeSat = new() { Text = "0.00001500", Location = new Point(735, 123), Width = 95 };

            // Row 5: Dual coin-fraction + satoshi live preview row
            _lblUtxoDualSummary = new()
            {
                Text = "OLED -> Amt: 0.00030000 BTC (30,000 sat) | Fee: 0.00001500 BTC (1,500 sat)",
                Location = new Point(15, 159),
                AutoSize = true,
                Font = new Font("Consolas", 9f, FontStyle.Bold),
                ForeColor = Color.DarkSlateBlue
            };

            // Row 6: Sign, Broadcast, Fee Speed, Live vBytes summary
            _btnUtxoSign = new() { Text = "Sign & Reconstruct UTXO Raw Tx", Location = new Point(15, 192), Size = new Size(260, 32), Enabled = false };
            _btnUtxoBroadcast = new() { Text = "Broadcast UTXO Raw Tx", Location = new Point(285, 192), Size = new Size(210, 32), Enabled = false };

            grpParams.Controls.Add(new Label { Text = "Speed:", Location = new Point(510, 198), AutoSize = true });
            _cmbUtxoFeeTier = new() { Location = new Point(560, 195), Width = 72, DropDownStyle = ComboBoxStyle.DropDownList };
            _cmbUtxoFeeTier.Items.AddRange(new object[] { "Eco", "Std", "Fast" });
            _cmbUtxoFeeTier.SelectedIndex = 1;

            _lblUtxoFeeInfo = new() { Text = "Rate: - sat/vB", Location = new Point(642, 198), AutoSize = true, ForeColor = Color.DimGray };

            grpParams.Controls.AddRange(new Control[]
            {
                _cmbUtxoIn1, _cmbUtxoIn2, _cmbUtxoIn3,
                _txtUtxoTo, _txtUtxoOutSat, _txtUtxoFeeSat,
                _lblUtxoDualSummary,
                _btnUtxoSign, _btnUtxoBroadcast, _cmbUtxoFeeTier, _lblUtxoFeeInfo
            });
            tab.Controls.AddRange(new Control[] { grpNet, grpWallet, grpParams });
        }
        private void BuildGppTab(TabPage tab)
        {
            GroupBox grpNet = new() { Text = "1. GPP Coin & Environment", Location = new Point(12, 10), Size = new Size(845, 65) };
            grpNet.Controls.Add(new Label { Text = "Coin:", Location = new Point(15, 28), AutoSize = true });
            _cmbGppCoin = new() { Location = new Point(60, 24), Width = 100, DropDownStyle = ComboBoxStyle.DropDownList };
            _cmbGppCoin.Items.AddRange(new object[] { "gpp", "irr", "2zr" });
            _cmbGppCoin.SelectedIndex = 0;

            grpNet.Controls.Add(new Label { Text = "Environment:", Location = new Point(185, 28), AutoSize = true });
            _cmbGppNetwork = new() { Location = new Point(275, 24), Width = 150, DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat };
            _cmbGppNetwork.Items.AddRange(new object[] { "Mainnet", "Testnet" });
            _cmbGppNetwork.SelectedIndex = 0; // Mainnet

            grpNet.Controls.Add(new Label { Text = "boxB..", Location = new Point(445, 28), AutoSize = true, ForeColor = Color.DimGray });
            grpNet.Controls.AddRange(new Control[] { _cmbGppCoin, _cmbGppNetwork });

            _cmbGppGraphFrom = new();
            GroupBox grpWallet = CreateMyWalletGroupBox(
                out _btnGppReadAddr,
                out _btnGppFetchInfo,
                out _txtGppMyAddr,
                out _lblGppMyBal,
                cmbGraphFrom: _cmbGppGraphFrom);

            GroupBox grpParams = new() { Text = "3. GPP Transfer Parameters (Fixed Fee)", Location = new Point(12, 224), Size = new Size(845, 195) };

            grpParams.Controls.Add(new Label { Text = "Graph To:", Location = new Point(15, 30), AutoSize = true });
            _cmbGppGraphTo = new() { Location = new Point(135, 27), Width = 310, DropDownStyle = ComboBoxStyle.DropDown };

            grpParams.Controls.Add(new Label { Text = "To Wallet:", Location = new Point(15, 70), AutoSize = true });
            _txtGppWalletTo = new() { PlaceholderText = "boxB... (Mainnet) or tboxB... (Testnet)", Location = new Point(135, 67), Width = 590 };

            grpParams.Controls.Add(new Label { Text = "Amount:", Location = new Point(15, 110), AutoSize = true });
            _txtGppAmount = new() { Text = "10.00000000", Location = new Point(135, 107), Width = 140 };

            grpParams.Controls.Add(new Label { Text = "Order ID (Opt):", Location = new Point(305, 110), AutoSize = true });
            _txtGppOrderId = new() { Text = "1001", Location = new Point(415, 107), Width = 170 };

            _btnGppSign = new() { Text = "Sign & Build GPP Broadcast Parcel", Location = new Point(15, 148), Size = new Size(260, 32), Enabled = false };
            _btnGppBroadcast = new() { Text = "Broadcast GPP Order", Location = new Point(285, 148), Size = new Size(210, 32), Enabled = false };

            grpParams.Controls.AddRange(new Control[] { _cmbGppGraphTo, _txtGppWalletTo, _txtGppAmount, _txtGppOrderId, _btnGppSign, _btnGppBroadcast });
            UpdateGppPreset();

            tab.Controls.AddRange(new Control[] { grpNet, grpWallet, grpParams });
        }
        private void BuildSolTab(TabPage tab)
        {
            GroupBox grpNet = new() { Text = "1. Solana Asset & Cluster Selection", Location = new Point(12, 10), Size = new Size(845, 65) };

            grpNet.Controls.Add(new Label { Text = "Coin:", Location = new Point(15, 28), AutoSize = true });
            _cmbSolCoin = new() { Location = new Point(60, 24), Width = 95, DropDownStyle = ComboBoxStyle.DropDownList };
            _cmbSolCoin.Items.AddRange(new object[] { "sol", "usdc", "eurc", "usdt" });
            _cmbSolCoin.SelectedIndex = 0;

            grpNet.Controls.Add(new Label { Text = "Environment:", Location = new Point(175, 28), AutoSize = true });
            _cmbSolNetwork = new() { Location = new Point(265, 24), Width = 155, DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat };
            _cmbSolNetwork.Items.AddRange(new object[] { "Mainnet", "Testnet" });
            _cmbSolNetwork.SelectedIndex = 0; // Mainnet

            //grpNet.Controls.Add(new Label { Text = "Ed25519 + Zero-Trust On-Device PDA | Base Fee = 5,000 lamports", Location = new Point(435, 28), AutoSize = true, ForeColor = Color.DimGray });
            //grpNet.Controls.AddRange(new Control[] { _cmbSolCoin, _cmbSolNetwork });

            _lblSolRateInfo = new()
            {
                Text = "Rate: Click [Refresh Rate] (SOL -> USDT / USDC)",
                Location = new Point(435, 28),
                AutoSize = true,
                Font = new Font("Segoe UI", 9f, FontStyle.Bold),
                ForeColor = Color.DarkSlateBlue
            };
            grpNet.Controls.AddRange(new Control[] { _cmbSolCoin, _cmbSolNetwork, _lblSolRateInfo });

            GroupBox grpWallet = CreateMyWalletGroupBox(out _btnSolReadAddr, out _btnSolFetchInfo, out _txtSolMyAddr, out _lblSolMyBal);

            GroupBox grpParams = new() { Text = "3. Solana Transfer / SPL TransferChecked Parameters", Location = new Point(12, 188), Size = new Size(845, 195) };
            grpParams.Controls.Add(new Label { Text = "To Address:", Location = new Point(15, 30), AutoSize = true });
            _txtSolTo = new() { PlaceholderText = "Base58 Solana Address...", Location = new Point(110, 27), Width = 420, Font = new Font("Consolas", 9f) };

            grpParams.Controls.Add(new Label { Text = "Amount:", Location = new Point(545, 30), AutoSize = true });
            _txtSolAmount = new() { Text = "0.01", Location = new Point(645, 27), Width = 110 };

            grpParams.Controls.Add(new Label { Text = "Blockhash:", Location = new Point(15, 70), AutoSize = true });
            _txtSolBlockhash = new() { Text = "", Location = new Point(110, 67), Width = 420, Font = new Font("Consolas", 9f) };

            grpParams.Controls.Add(new Label { Text = "Fee (lamports):", Location = new Point(545, 70), AutoSize = true });
            _txtSolFeeLamports = new() { Text = "5000", Location = new Point(645, 67), Width = 110 };

            _lblSolDualSummary = new()
            {
                Text = "OLED -> Amt: 0.01000000 SOL (10,000,000 lamports) | Fee: 0.00000500 SOL (5,000 lamports)",
                Location = new Point(15, 108),
                AutoSize = true,
                Font = new Font("Consolas", 9f, FontStyle.Bold),
                ForeColor = Color.DarkSlateBlue
            };

            _btnSolSign = new() { Text = "Sign & Reconstruct SOL / SPL Tx", Location = new Point(15, 145), Size = new Size(260, 32), Enabled = false };
            _btnSolBroadcast = new() { Text = "Broadcast SOL Raw Tx", Location = new Point(285, 145), Size = new Size(210, 32), Enabled = false };

            grpParams.Controls.AddRange(new Control[]
            {
                _txtSolTo, _txtSolAmount, _txtSolBlockhash, _txtSolFeeLamports,
                _lblSolDualSummary, _btnSolSign, _btnSolBroadcast
            });
            tab.Controls.AddRange(new Control[] { grpNet, grpWallet, grpParams });
        }
        private void BuildZklTab(TabPage tab)
        {
            GroupBox grpNet = new() { Text = "1. ZK-Lock Coin, Environment & Session Index (nnmod251 | zklock168)", Location = new Point(12, 10), Size = new Size(960, 65) };

            grpNet.Controls.Add(new Label { Text = "Coin:", Location = new Point(15, 28), AutoSize = true });
            _cmbZklCoin = new() { Location = new Point(60, 24), Width = 95, DropDownStyle = ComboBoxStyle.DropDownList };
            _cmbZklCoin.Items.AddRange(new object[] { "azm" });
            _cmbZklCoin.SelectedIndex = 0;

            grpNet.Controls.Add(new Label { Text = "Environment:", Location = new Point(175, 28), AutoSize = true });
            _cmbZklNetwork = new() { Location = new Point(265, 24), Width = 135, DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat };
            _cmbZklNetwork.Items.AddRange(new object[] { "Mainnet", "Testnet" });
            _cmbZklNetwork.SelectedIndex = 0; // Mainnet

            grpNet.Controls.Add(new Label { Text = "Session #:", Location = new Point(420, 28), AutoSize = true });
            _numZklSession = new() { Location = new Point(492, 25), Width = 75, Minimum = 0, Maximum = 999999, Value = 0 };

            grpNet.Controls.Add(new Label
            {
                Text = "Session 0 = Genesis Lock (A_0); increment Session # for each change lock.",
                Location = new Point(580, 28),
                AutoSize = true,
                ForeColor = Color.DimGray
            });

            grpNet.Controls.AddRange(new Control[] { _cmbZklCoin, _cmbZklNetwork, _numZklSession });

            GroupBox grpWallet = CreateMyWalletGroupBox(
                out _btnZklReadLock,
                out _btnZklFetchInfo,
                out _txtZklMyLock,
                out _lblZklMyBal,
                addrLabel: "Session Lock:",
                readBtnText: "Read Session Lock");

            GroupBox grpParams = new() { Text = "3. AZM Modular NN Spend Parameters (Zero-Fee ZK-Lock)", Location = new Point(12, 188), Size = new Size(960, 195) };

            grpParams.Controls.Add(new Label { Text = "To Lock / Addr:", Location = new Point(15, 30), AutoSize = true });
            _txtZklTo = new() { PlaceholderText = "azm1...", Location = new Point(125, 27), Width = 540, Font = new Font("Consolas", 9.5f) };

            grpParams.Controls.Add(new Label { Text = "Amount (AZM):", Location = new Point(680, 30), AutoSize = true });
            _txtZklAmount = new() { Text = "25.5", Location = new Point(785, 27), Width = 140 };

            _lblZklDualSummary = new()
            {
                Text = "OLED -> Coin: AZM | Chain: testnet | Acct #0 | Session #0 | Fee: 0.00000000",
                Location = new Point(15, 74),
                AutoSize = true,
                Font = new Font("Consolas", 9f, FontStyle.Bold),
                ForeColor = Color.DarkSlateBlue
            };

            _btnZklSign = new() { Text = "Sign AZM ZK-Lock Spend (nnmod251)", Location = new Point(15, 118), Size = new Size(280, 34), Enabled = false };

            grpParams.Controls.AddRange(new Control[]
            {
                _txtZklTo, _txtZklAmount, _lblZklDualSummary, _btnZklSign
            });


            tab.Controls.AddRange(new Control[] { grpNet, grpWallet, grpParams });
        }

        private void BuildSignTab(TabPage tab)
        {
            GroupBox grpNet = new() { Text = "1. Curve & Environment Selection", Location = new Point(12, 10), Size = new Size(960, 65) };

            grpNet.Controls.Add(new Label { Text = "Curve:", Location = new Point(15, 28), AutoSize = true });
            _cmbGenCurve = new() { Location = new Point(65, 24), Width = 120, DropDownStyle = ComboBoxStyle.DropDownList };
            _cmbGenCurve.Items.AddRange(new object[] { "secp256k1", "secp256r1", "ed25519" });
            _cmbGenCurve.SelectedIndex = 0;

            grpNet.Controls.Add(new Label { Text = "Environment:", Location = new Point(205, 28), AutoSize = true });
            _cmbGenNetwork = new() { Location = new Point(295, 24), Width = 140, DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat };
            _cmbGenNetwork.Items.AddRange(new object[] { "Mainnet", "Testnet" });
            _cmbGenNetwork.SelectedIndex = 0;

            grpNet.Controls.Add(new Label
            {
                Text = "Offline attestation signing on TallySafe OLED [ACP] with portable XML export.",
                Location = new Point(455, 28),
                AutoSize = true,
                ForeColor = Color.DimGray
            });
            grpNet.Controls.AddRange(new Control[] { _cmbGenCurve, _cmbGenNetwork });

            GroupBox grpWallet = CreateMyWalletGroupBox(
                out _btnGenReadPub,
                out _btnGenFetchInfo,
                out _txtGenPubKey,
                out _lblGenInfo,
                addrLabel: "Public Key:",
                readBtnText: "Read Public Key");
            _btnGenFetchInfo.Visible = false;
            _lblGenInfo.Location = new Point(185, 64);
            _lblGenInfo.Text = "Read your device public key for the selected curve & account.";

            GroupBox grpParams = new() { Text = "3. Input Text, Timestamp & SHA-256 Digest", Location = new Point(12, 188), Size = new Size(960, 248) };

            grpParams.Controls.Add(new Label { Text = "Input Text:", Location = new Point(15, 26), AutoSize = true });
            _txtGenInput = new()
            {
                Text = "Hello TallySafe!",
                Location = new Point(105, 22),
                Size = new Size(835, 58),
                Multiline = true,
                ScrollBars = ScrollBars.Vertical,
                Font = new Font("Consolas", 9.5f)
            };

            grpParams.Controls.Add(new Label { Text = "Timestamp:", Location = new Point(15, 92), AutoSize = true });
            _txtGenTimestamp = new()
            {
                Text = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss 'UTC'"),
                Location = new Point(105, 88),
                Width = 230,
                Font = new Font("Consolas", 9.5f)
            };
            _btnGenStampNow = new() { Text = "Now (UTC)", Location = new Point(345, 87), Size = new Size(95, 26) };

            _chkGenSha256Only = new()
            {
                Text = "Send SHA-256 digest only to TallySafe (instead of full raw text)",
                Location = new Point(465, 91),
                AutoSize = true,
                Checked = false
            };

            grpParams.Controls.Add(new Label { Text = "SHA-256:", Location = new Point(15, 126), AutoSize = true });
            _txtGenSha256 = new()
            {
                Location = new Point(105, 122),
                Width = 835,
                ReadOnly = true,
                BackColor = Color.WhiteSmoke,
                Font = new Font("Consolas", 9.5f)
            };

            _btnGenSign = new() { Text = "Sign General Payload on TallySafe", Location = new Point(15, 168), Size = new Size(260, 34), Enabled = false };
            _btnGenExportXml = new() { Text = "Export Signed XML...", Location = new Point(285, 168), Size = new Size(210, 34), Enabled = false };

            grpParams.Controls.AddRange(new Control[]
            {
                _txtGenInput, _txtGenTimestamp, _btnGenStampNow,
                _chkGenSha256Only, _txtGenSha256,
                _btnGenSign, _btnGenExportXml
            });

            tab.Controls.AddRange(new Control[] { grpNet, grpWallet, grpParams });
        }

        private void BuildVerifyTab(TabPage tab)
        {
            GroupBox grpNet = new() { Text = "1. Verification Curve, Environment & XML Import", Location = new Point(12, 10), Size = new Size(960, 65) };

            _btnVerImportXml = new() { Text = "Import Signed XML...", Location = new Point(15, 23), Size = new Size(175, 28) };

            grpNet.Controls.Add(new Label { Text = "Curve:", Location = new Point(210, 28), AutoSize = true });
            _cmbVerCurve = new() { Location = new Point(260, 24), Width = 120, DropDownStyle = ComboBoxStyle.DropDownList, Enabled = false };
            _cmbVerCurve.Items.AddRange(new object[] { "secp256k1", "secp256r1", "ed25519" });
            _cmbVerCurve.SelectedIndex = 0;

            grpNet.Controls.Add(new Label { Text = "Environment:", Location = new Point(400, 28), AutoSize = true });
            _cmbVerNetwork = new() { Location = new Point(490, 24), Width = 130, DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat, Enabled = false };
            _cmbVerNetwork.Items.AddRange(new object[] { "Mainnet", "Testnet" });
            _cmbVerNetwork.SelectedIndex = 0;

            grpNet.Controls.Add(new Label
            {
                Text = "Import an attestation XML to inspect and verify on Host + TallySafe OLED.",
                Location = new Point(632, 28),
                AutoSize = true,
                ForeColor = Color.DimGray
            });
            grpNet.Controls.AddRange(new Control[] { _btnVerImportXml, _cmbVerCurve, _cmbVerNetwork });

            GroupBox grpSigner = new()
            {
                Text = "2. Imported Signer Public Key & Timestamp",
                Location = new Point(12, 82),
                Size = new Size(960, 96)
            };

            grpSigner.Controls.Add(new Label { Text = "Public Key:", Location = new Point(15, 27), AutoSize = true });
            _txtVerPubKey = new()
            {
                Location = new Point(105, 23),
                Width = 835,
                ReadOnly = true,
                BackColor = Color.WhiteSmoke,
                Font = new Font("Consolas", 9.5f)
            };

            grpSigner.Controls.Add(new Label { Text = "Timestamp:", Location = new Point(15, 60), AutoSize = true });
            _txtVerTimestamp = new()
            {
                Location = new Point(105, 56),
                Width = 260,
                ReadOnly = true,
                BackColor = Color.WhiteSmoke,
                Font = new Font("Consolas", 9.5f)
            };

            _chkVerSha256Only = new()
            {
                Text = "Signed as SHA-256 digest only",
                Location = new Point(390, 59),
                AutoSize = true,
                Enabled = false,
                Checked = false
            };

            grpSigner.Controls.AddRange(new Control[] { _txtVerPubKey, _txtVerTimestamp, _chkVerSha256Only });

            GroupBox grpParams = new() { Text = "3. Imported Message, SHA-256 Digest & Base64 Signature", Location = new Point(12, 186), Size = new Size(960, 265) };

            grpParams.Controls.Add(new Label { Text = "Input Text:", Location = new Point(15, 26), AutoSize = true });
            _txtVerInput = new()
            {
                Location = new Point(105, 22),
                Size = new Size(835, 58),
                Multiline = true,
                ScrollBars = ScrollBars.Vertical,
                ReadOnly = true,
                BackColor = Color.WhiteSmoke,
                Font = new Font("Consolas", 9.5f)
            };

            grpParams.Controls.Add(new Label { Text = "SHA-256:", Location = new Point(15, 90), AutoSize = true });
            _txtVerSha256 = new()
            {
                Location = new Point(105, 86),
                Width = 835,
                ReadOnly = true,
                BackColor = Color.WhiteSmoke,
                Font = new Font("Consolas", 9.5f)
            };

            grpParams.Controls.Add(new Label { Text = "Sig (B64):", Location = new Point(15, 124), AutoSize = true });
            _txtVerSigB64 = new()
            {
                Location = new Point(105, 120),
                Width = 835,
                ReadOnly = true,
                BackColor = Color.WhiteSmoke,
                Font = new Font("Consolas", 9.5f)
            };

            _btnVerExecute = new() { Text = "Verify Signature (Host + TallySafe OLED)", Location = new Point(15, 174), Size = new Size(300, 34), Enabled = true };

            grpParams.Controls.AddRange(new Control[]
            {
                _txtVerInput, _txtVerSha256, _txtVerSigB64, _btnVerExecute
            });

            tab.Controls.AddRange(new Control[] { grpNet, grpSigner, grpParams });
        }


        private uint CurrentAccountIndex => (uint)_numAccount.Value;

        private void WireEvents()
        {
            _client.RawLog += msg => BeginInvoke(() => AppendLog(msg));
            _btnRefresh.Click += (_, _) => RefreshComPorts();
            _btnClearLog.Click += (_, _) => _txtOutput.Clear();

            _btnCopyLog.Click += (_, _) =>
            {
                if (!string.IsNullOrEmpty(_txtOutput.Text))
                {
                    Clipboard.SetText(_txtOutput.Text);
                    AppendLog("[SYS] Console output copied to clipboard.");
                }
            };

            _btnRefreshRate.Click += async (_, _) => await RefreshActiveCoinRateAsync();
            _tabs.SelectedIndexChanged += (_, _) => UpdateActiveTabRateDisplay();

            _cmbTransport.SelectedIndexChanged += (_, _) =>
            {
                bool isCom = (_cmbTransport.SelectedIndex == 1);
                _cmbPorts.Enabled = !_client.IsOpen;
                _cmbBaud.Enabled = !_client.IsOpen && isCom;
                RefreshComPorts();
            };


            _numAccount.ValueChanged += (_, _) =>
            {
                ResetEvmState();
                ResetUtxoState();
                ResetGppState();
                ResetSolState();
                ResetZklState();
                ResetGeneralState();

                AppendLog($"[ACCOUNT] Switched active wallet index to Account #{CurrentAccountIndex}.");
            };

            _btnConnect.Click += async (_, _) =>
            {
                if (_client.IsOpen)
                {
                    _client.Close();
                    SetConnectedUi(false);
                    AppendLog("[SYS] Disconnected.");
                    return;
                }

                try
                {
                    if (_cmbTransport.SelectedIndex == 0)
                    {
                        var hids = TallySafeSerialClient.EnumerateTallySafeHidDevices();
                        int idx = _cmbPorts.SelectedIndex;
                        if (hids.Count == 0 || idx < 0 || idx >= hids.Count)
                        {
                            MessageBox.Show("Select a valid HID device first.", "HID Error");
                            return;
                        }

                        //_client.OpenHid(hids[idx].DevicePath); // Or hids[idx] / idx depending on your OpenHid signature
                        _client.OpenHid(hids[idx]);

                        SetConnectedUi(true);
                        AppendLog($"[SYS] Connected via Custom HID (#{idx + 1}): {_client.ConnectedLabel}");
                    }
                    else if (_cmbPorts.SelectedItem is string port)
                    {
                        int baud = int.TryParse(_cmbBaud.Text, out int b) ? b : 115200;
                        _client.Open(port, baud);
                        SetConnectedUi(true);
                        AppendLog($"[SYS] Connected to {port} @ {baud} bps.");
                    }
                    else
                    {
                        MessageBox.Show("Select a valid COM port first.", "COM Error");
                        return;
                    }

                    // Auto-query PING# and HUID# on connect
                    string pong = await _client.SendAndWaitAsync("PING#", 2500);
                    string huid = await _client.SendAndWaitAsync("HUID#", 2500);
                    AppendLog($"[STATUS] {pong} | {huid}");
                }
                catch (Exception ex)
                {
                    _client.Close();
                    SetConnectedUi(false);
                    MessageBox.Show(ex.Message, "Connection Error");
                }
            };

            _btnPing.Click += async (_, _) =>
            {
                try
                {
                    string reply = await _client.SendAndWaitAsync("PING#");
                    AppendLog($"[PING] Device replied: {reply}");
                }
                catch (Exception ex) { AppendLog($"[ERR] {ex.Message}"); }
            };

            _btnHuid.Click += async (_, _) =>
            {
                try
                {
                    string reply = await _client.SendAndWaitAsync("HUID#");
                    AppendLog($"[HUID] Device replied: {reply}");
                }
                catch (Exception ex) { AppendLog($"[ERR] {ex.Message}"); }
            };

            _client.DeviceHandshakeReceived += token => BeginInvoke(() =>
            {
                AppendLog($"[HANDSHAKE] TallySafe awake token received: {token}");
            });

            // Dynamic Mainnet / Testnet & Coin presets (reset derived state on switch)
            void ResetEvmState()
            {
                UpdateEvmChainPreset();
                _txtEvmMyAddr.Clear();
                _lblEvmMyBal.Text = "Balance: -";
                _txtEvmTo.Clear();
                _txtEvmNonce.Text = "0";
                _lastEvmFees = null;
                _lastEvmRawTxHex = null;
                _lastEvmVerifySummary = null;
                _btnEvmBroadcast.Enabled = false;

                bool evmTest = _cmbEvmNetwork.SelectedIndex == 1;
                ApplyEnvironmentTint(_cmbEvmNetwork, evmTest);
                ApplyEnvironmentTint(_txtEvmMyAddr, evmTest);

                InvalidateEvmTx();
                UpdateEvmDualPreview();
            }
            _cmbEvmCoin.SelectedIndexChanged += (_, _) => { ResetEvmState(); };
            _cmbEvmNetwork.SelectedIndexChanged += (_, _) =>
            {
                ResetEvmState();
                AppendLog($"[EVM] Switched to {_cmbEvmCoin.Text.ToUpperInvariant()} {_cmbEvmNetwork.Text}.");
                if (_cmbEvmNetwork.SelectedIndex == 1) NotifyTestnetSwitch("EVM", _cmbEvmCoin.Text);
            };

            void ResetUtxoState()
            {
                UpdateUtxoPreset();
                _txtUtxoMyAddr.Clear();
                _lblUtxoMyBal.Text = "Balance: -";
                PopulateUtxoDropdowns(Array.Empty<UtxoItemInfo>());
                _lastUtxoFees = null;
                _lastUtxoRawTxHex = null;
                _lastUtxoVerifySummary = null;
                _lblUtxoFeeInfo.Text = "Rate: - sat/vB";
                _btnUtxoBroadcast.Enabled = false;

                bool utxoTest = _cmbUtxoNetwork.SelectedIndex == 1;
                ApplyEnvironmentTint(_cmbUtxoNetwork, utxoTest);
                ApplyEnvironmentTint(_txtUtxoMyAddr, utxoTest);

                InvalidateUtxoTx();
                UpdateUtxoDualPreview();
            }
            _cmbUtxoCoin.SelectedIndexChanged += (_, _) => { ResetUtxoState(); };
            _cmbUtxoNetwork.SelectedIndexChanged += (_, _) =>
            {
                ResetUtxoState();
                AppendLog($"[UTXO] Switched to {_cmbUtxoCoin.Text.ToUpperInvariant()} {_cmbUtxoNetwork.Text}.");
                if (_cmbUtxoNetwork.SelectedIndex == 1) NotifyTestnetSwitch("UTXO", _cmbUtxoCoin.Text);
            };

            void ResetGppState(bool clearAddress = true)
            {
                UpdateGppPreset();
                if (clearAddress)
                    _txtGppMyAddr.Clear();
                _lblGppMyBal.Text = "Balance: -";
                _lastGppOrderCsv = null;
                _btnGppBroadcast.Enabled = false;

                bool gppTest = _cmbGppNetwork.SelectedIndex == 1;
                ApplyEnvironmentTint(_cmbGppNetwork, gppTest);
                ApplyEnvironmentTint(_txtGppMyAddr, gppTest);

                InvalidateGppTx();
            }
            _cmbGppCoin.SelectedIndexChanged += (_, _) =>
            {
                ResetGppState(clearAddress: false);
                AppendLog($"[GPP] Switched token to {_cmbGppCoin.Text.ToUpperInvariant()} (unified boxB address preserved).");
            };
            _cmbGppNetwork.SelectedIndexChanged += (_, _) =>
            {
                _txtGppWalletTo.Clear();
                ResetGppState(clearAddress: true);
                AppendLog($"[GPP] Switched to {_cmbGppCoin.Text.ToUpperInvariant()} {_cmbGppNetwork.Text}.");
                if (_cmbGppNetwork.SelectedIndex == 1) NotifyTestnetSwitch("GPP", _cmbGppCoin.Text);
            };

            void ResetSolState()
            {
                _txtSolMyAddr.Clear();
                _lblSolMyBal.Text = "Balance: -";
                _txtSolTo.Clear();
                _txtSolBlockhash.Clear();
                _lastSolRawTxBase64 = null;
                _btnSolBroadcast.Enabled = false;

                bool solTest = _cmbSolNetwork.SelectedIndex == 1;
                ApplyEnvironmentTint(_cmbSolNetwork, solTest);
                ApplyEnvironmentTint(_txtSolMyAddr, solTest);

                InvalidateSolTx();
                UpdateSolDualPreview();
                UpdateActiveTabRateDisplay();
            }
            _cmbSolCoin.SelectedIndexChanged += (_, _) => { ResetSolState(); };
            _cmbSolNetwork.SelectedIndexChanged += (_, _) =>
            {
                ResetSolState();
                AppendLog($"[SOL] Switched to {_cmbSolCoin.Text.ToUpperInvariant()} {_cmbSolNetwork.Text}.");
                if (_cmbSolNetwork.SelectedIndex == 1) NotifyTestnetSwitch("SOL", _cmbSolCoin.Text);
            };

            void ResetZklState()
            {
                _txtZklMyLock.Clear();
                _lblZklMyBal.Text = "Balance: -";
                _txtZklTo.Clear();

                bool zkpTest = _cmbZklNetwork.SelectedIndex == 1;
                ApplyEnvironmentTint(_cmbZklNetwork, zkpTest);
                ApplyEnvironmentTint(_txtZklMyLock, zkpTest);

                UpdateZklPreview();
            }
            _cmbZklCoin.SelectedIndexChanged += (_, _) => { ResetZklState(); };
            _cmbZklNetwork.SelectedIndexChanged += (_, _) =>
            {
                ResetZklState();
                AppendLog($"[ZKL] Switched to {_cmbZklCoin.Text.ToUpperInvariant()} {_cmbZklNetwork.Text} (Session #{(uint)_numZklSession.Value}).");
                if (_cmbZklNetwork.SelectedIndex == 1) NotifyTestnetSwitch("ZKL", _cmbZklCoin.Text);
            };

            _numZklSession.ValueChanged += (_, _) => { ResetZklState(); AppendLog($"[ZKL] Switched to {_cmbZklCoin.Text.ToUpperInvariant()} {_cmbZklNetwork.Text} (Session #{(uint)_numZklSession.Value})."); };

            void InvalidateGeneralTx()
            {
                _lastGenSigned = null;
                UpdateBroadcastButtonVisual(_btnGenExportXml, false, _cmbGenNetwork.SelectedIndex == 1);
            }

            void ResetGeneralState()
            {
                _txtGenPubKey.Clear();
                bool genTest = _cmbGenNetwork.SelectedIndex == 1;
                ApplyEnvironmentTint(_cmbGenNetwork, genTest);
                ApplyEnvironmentTint(_txtGenPubKey, genTest);
                InvalidateGeneralTx();
                UpdateGeneralPreview();
            }

            _cmbGenCurve.SelectedIndexChanged += (_, _) =>
            {
                ResetGeneralState();
                AppendLog($"[FREE SIGN] Switched curve to {_cmbGenCurve.Text}.");
            };
            _cmbGenNetwork.SelectedIndexChanged += (_, _) =>
            {
                ResetGeneralState();
                AppendLog($"[FREE SIGN] Switched to {_cmbGenCurve.Text} {_cmbGenNetwork.Text}.");
                if (_cmbGenNetwork.SelectedIndex == 1) NotifyTestnetSwitch("Free Sign", _cmbGenCurve.Text);
            };
            _btnGenStampNow.Click += (_, _) =>
            {
                _txtGenTimestamp.Text = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss 'UTC'");
                InvalidateGeneralTx();
                UpdateGeneralPreview();
            };
            _txtGenInput.TextChanged += (_, _) => { InvalidateGeneralTx(); UpdateGeneralPreview(); };
            _txtGenTimestamp.TextChanged += (_, _) => { InvalidateGeneralTx(); UpdateGeneralPreview(); };

            _chkGenSha256Only.CheckedChanged += (_, _) =>
            {
                InvalidateGeneralTx();
                UpdateGeneralPreview();
                if (_chkGenSha256Only.Checked)
                {
                    MessageBox.Show(
                        "In SHA-256 mode, TallySafe OLED will display only a 64-hex hash instead of human-readable text.\n\n" +
                        "Recommended: Keep unchecked for short readable messages; use SHA-256 only for large or multiline files.",
                        "Blind SHA-256 Signing Mode",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning);
                }
            };

            _btnGenReadPub.Click += async (_, _) => await ReadMyGeneralPubKeyAsync();
            _btnGenSign.Click += async (_, _) => await RunGeneralSignFlowAsync();
            _btnGenExportXml.Click += (_, _) => ExportLastGeneralXml();

            _btnVerImportXml.Click += (_, _) => ImportGeneralVerifyXml();
            _btnVerExecute.Click += async (_, _) => await RunGeneralVerifyFlowAsync();


            void InvalidateEvmTx()
            {
                _lastEvmRawTxHex = null;
                _lastEvmVerifySummary = null;
                UpdateBroadcastButtonVisual(_btnEvmBroadcast, false, _cmbEvmNetwork.SelectedIndex == 1);
            }

            void InvalidateUtxoTx()
            {
                _lastUtxoRawTxHex = null;
                _lastUtxoVerifySummary = null;
                UpdateBroadcastButtonVisual(_btnUtxoBroadcast, false, _cmbUtxoNetwork.SelectedIndex == 1);
            }

            void InvalidateGppTx()
            {
                _lastGppOrderCsv = null;
                UpdateBroadcastButtonVisual(_btnGppBroadcast, false, _cmbGppNetwork.SelectedIndex == 1);
            }

            void InvalidateSolTx()
            {
                _lastSolRawTxBase64 = null;
                UpdateBroadcastButtonVisual(_btnSolBroadcast, false, _cmbSolNetwork.SelectedIndex == 1);
            }

            // Auto-invalidate cached signed tx whenever transaction parameters change
            _txtEvmNonce.TextChanged += (_, _) => InvalidateEvmTx();
            _txtEvmTo.TextChanged += (_, _) => InvalidateEvmTx();
            _txtEvmValueEth.TextChanged += (_, _) => { InvalidateEvmTx(); UpdateEvmDualPreview(); };
            _txtEvmMaxFeeGwei.TextChanged += (_, _) => { InvalidateEvmTx(); UpdateEvmDualPreview(); };
            _txtEvmMaxPrioGwei.TextChanged += (_, _) => InvalidateEvmTx();
            _txtEvmGasLimit.TextChanged += (_, _) => { InvalidateEvmTx(); UpdateEvmDualPreview(); };

            _txtUtxoTo.TextChanged += (_, _) => InvalidateUtxoTx();
            _txtUtxoOutSat.TextChanged += (_, _) => { InvalidateUtxoTx(); RecalculateUtxoFeeBox(); };
            _txtUtxoFeeSat.TextChanged += (_, _) => { InvalidateUtxoTx(); UpdateUtxoDualPreview(); };
            _cmbUtxoIn1.SelectedIndexChanged += (_, _) => { InvalidateUtxoTx(); OnUtxoDropdownChanged(_cmbUtxoIn1); };
            _cmbUtxoIn2.SelectedIndexChanged += (_, _) => { InvalidateUtxoTx(); OnUtxoDropdownChanged(_cmbUtxoIn2); };
            _cmbUtxoIn3.SelectedIndexChanged += (_, _) => { InvalidateUtxoTx(); OnUtxoDropdownChanged(_cmbUtxoIn3); };

            _cmbGppGraphFrom.SelectedIndexChanged += (_, _) => InvalidateGppTx();
            _cmbGppGraphTo.SelectedIndexChanged += (_, _) => InvalidateGppTx();
            _txtGppWalletTo.TextChanged += (_, _) => InvalidateGppTx();
            _txtGppAmount.TextChanged += (_, _) => InvalidateGppTx();
            _txtGppOrderId.TextChanged += (_, _) => InvalidateGppTx();

            _txtSolTo.TextChanged += (_, _) => InvalidateSolTx();
            _txtSolAmount.TextChanged += (_, _) => { InvalidateSolTx(); UpdateSolDualPreview(); };
            _txtSolBlockhash.TextChanged += (_, _) => InvalidateSolTx();
            _txtSolFeeLamports.TextChanged += (_, _) => { InvalidateSolTx(); UpdateSolDualPreview(); };


            // Live fee tier & dual-unit preview triggers
            _cmbEvmFeeTier.SelectedIndexChanged += (_, _) => ApplySelectedEvmFeeTier();
            _cmbUtxoFeeTier.SelectedIndexChanged += (_, _) => RecalculateUtxoFeeBox();
            _txtSolFeeLamports.TextChanged += (_, _) => UpdateSolDualPreview();

            // My Wallet Info handlers
            _btnEvmReadAddr.Click += async (_, _) => await ReadMyEvmAddressAsync();
            _btnEvmFetchInfo.Click += async (_, _) => await FetchMyEvmInfoAsync();
            _btnUtxoReadAddr.Click += async (_, _) => await ReadMyUtxoAddressAsync();
            _btnUtxoFetchInfo.Click += async (_, _) => await FetchMyUtxoInfoAsync();
            _btnGppReadAddr.Click += async (_, _) => await ReadMyGppAddressAsync();
            _btnGppFetchInfo.Click += async (_, _) => await FetchMyGppInfoAsync();

            _btnSolReadAddr.Click += async (_, _) => await ReadMySolAddressAsync();
            _btnSolFetchInfo.Click += async (_, _) => await FetchMySolInfoAsync();

            // Sign & Broadcast handlers
            _btnEvmSign.Click += async (_, _) => await RunEvmSignFlowAsync();
            _btnUtxoSign.Click += async (_, _) => await RunUtxoSignFlowAsync();
            _btnGppSign.Click += async (_, _) => await RunGppSignFlowAsync();
            _btnSolSign.Click += async (_, _) => await RunSolSignFlowAsync();

            _btnEvmBroadcast.Click += async (_, _) => await BroadcastLastEvmAsync();
            _btnUtxoBroadcast.Click += async (_, _) => await BroadcastLastUtxoAsync();
            _btnGppBroadcast.Click += async (_, _) => await BroadcastLastGppAsync();
            _btnSolBroadcast.Click += async (_, _) => await BroadcastLastSolAsync();

            UpdateEvmChainPreset();
            UpdateUtxoPreset();

            UpdateEvmDualPreview();
            UpdateUtxoDualPreview();
            UpdateZklPreview();

            ApplyEnvironmentTint(_cmbEvmNetwork, _cmbEvmNetwork.SelectedIndex == 1);
            ApplyEnvironmentTint(_txtEvmMyAddr, _cmbEvmNetwork.SelectedIndex == 1);

            ApplyEnvironmentTint(_cmbUtxoNetwork, _cmbUtxoNetwork.SelectedIndex == 1);
            ApplyEnvironmentTint(_txtUtxoMyAddr, _cmbUtxoNetwork.SelectedIndex == 1);

            ApplyEnvironmentTint(_cmbGppNetwork, _cmbGppNetwork.SelectedIndex == 1);
            ApplyEnvironmentTint(_txtGppMyAddr, _cmbGppNetwork.SelectedIndex == 1);

            ApplyEnvironmentTint(_cmbSolNetwork, _cmbSolNetwork.SelectedIndex == 1);
            ApplyEnvironmentTint(_txtSolMyAddr, _cmbSolNetwork.SelectedIndex == 1);

            ApplyEnvironmentTint(_cmbZklNetwork, _cmbZklNetwork.SelectedIndex == 1);
            ApplyEnvironmentTint(_txtZklMyLock, _cmbZklNetwork.SelectedIndex == 1);

            ApplyEnvironmentTint(_cmbGenNetwork, _cmbGenNetwork.SelectedIndex == 1);
            ApplyEnvironmentTint(_txtGenPubKey, _cmbGenNetwork.SelectedIndex == 1);
            UpdateGeneralPreview();

            ApplyEnvironmentTint(_cmbVerNetwork, _cmbVerNetwork.SelectedIndex == 1);
            ApplyEnvironmentTint(_txtVerPubKey, _cmbVerNetwork.SelectedIndex == 1);

            SetupEnvironmentComboBox(_cmbEvmNetwork);
            SetupEnvironmentComboBox(_cmbUtxoNetwork);
            SetupEnvironmentComboBox(_cmbGppNetwork);
            SetupEnvironmentComboBox(_cmbSolNetwork);
            SetupEnvironmentComboBox(_cmbZklNetwork);
            SetupEnvironmentComboBox(_cmbGenNetwork);
            SetupEnvironmentComboBox(_cmbVerNetwork);
        }

        private string GetActiveTabCoinTag()
        {
            return _tabs?.SelectedIndex switch
            {
                0 => _cmbUtxoCoin.Text.Trim().ToLowerInvariant(),
                1 => _cmbEvmCoin.Text.Trim().ToLowerInvariant(),
                2 => _cmbSolCoin.Text.Trim().ToLowerInvariant(),
                3 => _cmbZklCoin.Text.Trim().ToLowerInvariant(),
                4 => _cmbGppCoin.Text.Trim().ToLowerInvariant(),
                _ => "btc"
            };
        }

        private async Task RefreshActiveCoinRateAsync()
        {
            string coinTag = GetActiveTabCoinTag();
            string source = _cmbExchange.Text;
            _btnRefreshRate.Enabled = false;
            try
            {
                if (_tabs.SelectedIndex == 2 && !string.Equals(coinTag, "sol", StringComparison.OrdinalIgnoreCase))
                {
                    var solQuote = await TallySafeBroadcaster.FetchCoinExchangeQuoteAsync("sol", source, AppendLog);
                    _cachedQuotes["sol"] = solQuote;
                    if (solQuote.PriceUsdt > 0m || solQuote.PriceUsdc > 0m)
                    {
                        AppendLog($"[EXCHANGE:{solQuote.Source}] SOL -> {solQuote.PriceUsdt:0.####} USDT | {solQuote.PriceUsdc:0.####} USDC (cached @ {solQuote.UpdatedAt:HH:mm:ss})");
                    }
                }

                var quote = await TallySafeBroadcaster.FetchCoinExchangeQuoteAsync(coinTag, source, AppendLog);
                _cachedQuotes[coinTag] = quote;

                UpdateActiveTabRateDisplay();
                if (quote.PriceUsdt <= 0m && quote.PriceUsdc <= 0m)
                {
                    AppendLog($"[EXCHANGE:{quote.Source}] {quote.Symbol} -> Not Found (0 USDT | 0 USDC)");
                }
                else
                {
                    string invTag = quote.Symbol.Equals("USDT", StringComparison.OrdinalIgnoreCase) ? " (inv)" : "";
                    AppendLog($"[EXCHANGE:{quote.Source}] {quote.Symbol} -> {quote.PriceUsdt:0.####} USDT | {quote.PriceUsdc:0.####} USDC{invTag} (cached @ {quote.UpdatedAt:HH:mm:ss})");
                }
            }
            catch (Exception ex)
            {
                AppendLog($"[EXCHANGE ERR] {ex.Message}");
            }
            finally
            {
                _btnRefreshRate.Enabled = true;
            }
        }
        private void UpdateActiveTabRateDisplay()
        {
            if (_lblSolRateInfo == null) return;
            string solCoinTag = _cmbSolCoin.Text.Trim().ToLowerInvariant();
            string sym = solCoinTag.ToUpperInvariant();

            if (_cachedQuotes.TryGetValue(solCoinTag, out var q) && (q.PriceUsdt > 0m || q.PriceUsdc > 0m))
            {
                _lblSolRateInfo.Text = $"1 {sym} = {q.PriceUsdt:0.####} USDT | {q.PriceUsdc:0.####} USDC ({q.Source} {q.UpdatedAt:HH:mm})";
            }
            else
            {
                _lblSolRateInfo.Text = $"Rate ({sym}): Click [Fetch] for USDT / USDC";
            }
        }
        private void ApplySelectedEvmFeeTier()
        {
            if (_lastEvmFees == null) return;
            var (maxF, prioF) = _cmbEvmFeeTier.SelectedIndex switch
            {
                0 => (_lastEvmFees.EcoMaxFee, _lastEvmFees.EcoPrioFee),
                2 => (_lastEvmFees.PriMaxFee, _lastEvmFees.PriPrioFee),
                _ => (_lastEvmFees.StdMaxFee, _lastEvmFees.StdPrioFee)
            };
            _txtEvmMaxFeeGwei.Text = ((ulong)Math.Ceiling(maxF)).ToString();
            _txtEvmMaxPrioGwei.Text = ((ulong)Math.Ceiling(prioF)).ToString();
            UpdateEvmDualPreview();
        }
        private static bool TryParseCoinToSat(string text, out ulong sat)
        {
            sat = 0;
            if (!decimal.TryParse(text.Trim(), NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite, CultureInfo.InvariantCulture, out decimal coinVal))
                return false;
            if (coinVal < 0m) return false;

            decimal scaled = coinVal * 100_000_000m;
            if (scaled != decimal.Truncate(scaled) || scaled > ulong.MaxValue)
                return false;

            sat = (ulong)scaled;
            return true;
        }

        private void UpdateEvmDualPreview()
        {
            if (_lblEvmDualSummary == null) return;
            string coin = _cmbEvmCoin.Text.ToUpperInvariant();

            if (!decimal.TryParse(_txtEvmValueEth.Text.Trim(), NumberStyles.Any, CultureInfo.InvariantCulture, out decimal valCoin))
                valCoin = 0m;
            if (!ulong.TryParse(_txtEvmMaxFeeGwei.Text.Trim(), out ulong maxFeeGwei))
                maxFeeGwei = 0;
            if (!ulong.TryParse(_txtEvmGasLimit.Text.Trim(), out ulong gasLimit))
                gasLimit = 21000;

            BigInteger valWei = new(valCoin * 1_000_000_000_000_000_000m);
            BigInteger totalFeeGwei = (BigInteger)maxFeeGwei * gasLimit;
            BigInteger totalFeeWei = totalFeeGwei * 1_000_000_000;
            decimal feeCoin = (decimal)totalFeeWei / 1_000_000_000_000_000_000m;
            string warn = (valCoin > 0m && feeCoin > valCoin) ? " [!]" : "";

            _lblEvmDualSummary.Text =
                $"OLED -> Amt: {valCoin:0.00000000} {coin} ({valWei:N0} wei) | Fee: {feeCoin:0.00000000} {coin} ({maxFeeGwei}g × {gasLimit:N0} = {totalFeeGwei:N0} Gwei){warn}";
        }
        private void UpdateUtxoDualPreview()
        {
            if (_lblUtxoDualSummary == null) return;
            string coin = _cmbUtxoCoin.Text.ToUpperInvariant();

            TryParseCoinToSat(_txtUtxoOutSat.Text, out ulong outSat);
            TryParseCoinToSat(_txtUtxoFeeSat.Text, out ulong feeSat);

            ulong totalIn = 0;
            foreach (var u in GetSelectedUtxos()) totalIn += u.ValueSat;

            ulong changeSat = totalIn >= (outSat + feeSat) ? (totalIn - outSat - feeSat) : 0;
            bool dustBurned = (totalIn > 0 && changeSat > 0 && changeSat < 546);
            ulong effectiveFee = dustBurned ? (feeSat + changeSat) : feeSat;

            decimal outCoin = (decimal)outSat / 100_000_000m;
            decimal feeCoin = (decimal)effectiveFee / 100_000_000m;
            string warn = (dustBurned || (outSat > 0 && effectiveFee > outSat)) ? " [!]" : "";

            _lblUtxoDualSummary.Text =
                $"OLED -> Amt: {outCoin:0.00000000} {coin} ({outSat:N0} sat) | Fee: {feeCoin:0.00000000} {coin} ({effectiveFee:N0} sat){warn}";
        }
        private void UpdateSolDualPreview(decimal? overrideAmt = null)
        {
            if (_lblSolDualSummary == null) return;
            string tag = _cmbSolCoin.Text.Trim().ToLowerInvariant();
            bool isSpl = TxBuilderSol.TryGetSplToken(tag, out var splToken);

            decimal amtVal;
            if (overrideAmt.HasValue)
            {
                amtVal = overrideAmt.Value;
            }
            else if (!decimal.TryParse(_txtSolAmount.Text.Trim(), NumberStyles.Any, CultureInfo.InvariantCulture, out amtVal) || amtVal < 0m)
            {
                amtVal = 0m;
            }

            if (!ulong.TryParse(_txtSolFeeLamports.Text.Trim(), out ulong feeLamports))
                feeLamports = 5000;

            decimal feeSol = (decimal)feeLamports / 1_000_000_000m;

            if (isSpl)
            {
                decimal scale = 1m;
                for (int i = 0; i < splToken.Decimals; i++) scale *= 10m;
                ulong rawUnits = (ulong)Math.Round(amtVal * scale);
                string ataFlag = (feeLamports >= TxBuilderSol.AtaRentLamports) ? " @" : "";

                _lblSolDualSummary.Text =
                    $"OLED -> Amt: {amtVal:0.000000} {splToken.Label} ({rawUnits:N0} units) | Fee: {feeSol:0.00000000} SOL ({feeLamports:N0} lamports){ataFlag}";
            }
            else
            {
                ulong lamports = (ulong)Math.Round(amtVal * 1_000_000_000m);
                string warn = (lamports > 0 && feeLamports > lamports) ? " [!]" : "";

                _lblSolDualSummary.Text =
                    $"OLED -> Amt: {amtVal:0.00000000} SOL ({lamports:N0} lamports) | Fee: {feeSol:0.00000000} SOL ({feeLamports:N0} lamports){warn}";
            }
        }
        private void RecalculateUtxoFeeBox()
        {
            if (_lastUtxoFees == null)
            {
                UpdateUtxoDualPreview();
                return;
            }
            ulong rate = _cmbUtxoFeeTier.SelectedIndex switch
            {
                0 => _lastUtxoFees.Economy,
                2 => _lastUtxoFees.Priority,
                _ => _lastUtxoFees.Standard
            };

            var selected = GetSelectedUtxos();
            int inCount = Math.Max(1, selected.Count);
            ulong totalIn = 0;
            foreach (var u in selected) totalIn += u.ValueSat;

            TryParseCoinToSat(_txtUtxoOutSat.Text, out ulong outSat);

            var (feeSat, vBytes, hasChange) = TallySafeBroadcaster.CalculateUtxoFee(inCount, totalIn, outSat, rate);
            _txtUtxoFeeSat.Text = ((decimal)feeSat / 100_000_000m).ToString("0.00000000", CultureInfo.InvariantCulture);
            _lblUtxoFeeInfo.Text = $"{selected.Count} in · {rate} sat/vB · {vBytes}vB ({(hasChange ? "2 out" : "1 out")})";
            UpdateUtxoDualPreview();
        }
        private void UpdateEvmChainPreset()
        {
            bool test = _cmbEvmNetwork.SelectedIndex == 1;
            string coin = _cmbEvmCoin.Text;
            _txtEvmChainId.Text = (coin, test) switch
            {
                ("eth", false) => "1",
                ("eth", true) => "11155111", // Sepolia
                ("bnb", false) => "56",
                ("bnb", true) => "97",       // BSC Testnet
                ("etc", false) => "61",       // Ethereum Classic Mainnet
                ("etc", true) => "63",       // Mordor Testnet
                _ => "1"
            };
        }
        private void UpdateUtxoPreset()
        {
            bool test = _cmbUtxoNetwork.SelectedIndex == 1;
            string coin = _cmbUtxoCoin.Text;
            _txtUtxoTo.Clear();
        }
        private string GetSelectedGppGraphDomain(ComboBox cmb)
        {
            if (cmb.SelectedItem is GppGraphInfo info)
                return info.Domain;
            string raw = cmb.Text.Trim();
            int dashIdx = raw.IndexOf('—');
            if (dashIdx >= 0)
                raw = raw[(dashIdx + 1)..].Trim();
            int bracketIdx = raw.IndexOf('[');
            if (bracketIdx >= 0)
                raw = raw[..bracketIdx].Trim();
            return raw;
        }

        private void UpdateGppPreset()
        {
            bool isTest = _cmbGppNetwork.SelectedIndex == 1;
            string coinTag = _cmbGppCoin.Text.Trim();

            _cmbGppGraphFrom.Items.Clear();
            _cmbGppGraphTo.Items.Clear();

            List<GppGraphInfo> graphs = TallySafeBroadcaster.GetAvailableGppGraphs(isTest, coinTag);
            foreach (var g in graphs)
            {
                _cmbGppGraphFrom.Items.Add(g);
                _cmbGppGraphTo.Items.Add(g);
            }

            if (_cmbGppGraphFrom.Items.Count > 0)
            {
                _cmbGppGraphFrom.SelectedIndex = 0;
                _cmbGppGraphTo.SelectedIndex = 0;
            }
            else
            {
                _cmbGppGraphFrom.SelectedIndex = -1;
                _cmbGppGraphTo.SelectedIndex = -1;
                _cmbGppGraphFrom.Text = string.Empty;
                _cmbGppGraphTo.Text = string.Empty;
            }

            string addr = _txtGppWalletTo.Text.Trim();
            if (!string.IsNullOrEmpty(addr) && !TxBuilderGpp.ValidateWalletAddress(addr, isTest))
            {
                _txtGppWalletTo.Clear();
            }

        }
        private async Task<string> FetchPubKeyAsync(string curveTag)
        {
            string resp = await _client.SendAndWaitAsync($"pubkey~{curveTag}#");
            var (cmd, tag, payload) = TallySafeSerialClient.ParseFrame(resp);
            if (cmd != "pubkey" || payload.StartsWith("err"))
                throw new InvalidOperationException($"Failed to read {curveTag} pubkey: {resp}");
            return payload;
        }


        // =====================================================================
        // MY WALLET INFO HANDLERS (DERIVE ADDRESS & FETCH LIVE ACCOUNT INFO)
        // =====================================================================
        // =====================================================================
        // MY WALLET INFO HANDLERS (DERIVE ADDRESS & FETCH LIVE ACCOUNT INFO)
        // =====================================================================
        private async Task<string> ReadMyEvmAddressAsync()
        {
            try
            {
                bool isTest = _cmbEvmNetwork.SelectedIndex == 1;
                string coin = _cmbEvmCoin.Text.Trim().ToLowerInvariant();
                string path = $"secp256k1|{coin}|base58|{(isTest ? "testnet" : "mainnet")}|{CurrentAccountIndex}";
                string pubHex = await FetchPubKeyAsync(path);
                string addr = TallySafeCrypto.K1_DeriveEthereumAddress(TallySafeCrypto.HexToBytes(pubHex));
                _txtEvmMyAddr.Text = addr;
                AppendLog($"[EVM WALLET #{CurrentAccountIndex}] ({path}) -> {addr}");
                return addr;
            }
            catch (Exception ex) { AppendLog($"[EVM WALLET ERR] {ex.Message}"); return ""; }
        }
        private async Task<string> ReadMyUtxoAddressAsync()
        {
            try
            {
                bool isTest = _cmbUtxoNetwork.SelectedIndex == 1;
                string coin = _cmbUtxoCoin.Text.Trim().ToLowerInvariant();
                string path = $"secp256k1|{coin}|segwit|{(isTest ? "testnet" : "mainnet")}|{CurrentAccountIndex}";
                string pubHex = await FetchPubKeyAsync(path);
                byte[] compPub33 = TallySafeCrypto.HexToBytes(pubHex);
                byte[] pkh20 = TallySafeCrypto.Hash160(compPub33);
                string hrp = (coin, isTest) switch
                {
                    ("btc", false) => "bc",
                    ("btc", true) => "tb",
                    ("ltc", false) => "ltc",
                    ("ltc", true) => "tltc",
                    _ => "bc"
                };
                string addr = TallySafeCrypto.EncodeSegWitAddress(hrp, pkh20);
                _txtUtxoMyAddr.Text = addr;
                AppendLog($"[UTXO WALLET #{CurrentAccountIndex}] ({path}) -> {addr}");
                return addr;
            }
            catch (Exception ex) { AppendLog($"[UTXO WALLET ERR] {ex.Message}"); return ""; }
        }
        private async Task<string> ReadMyGppAddressAsync()
        {
            try
            {
                bool isTest = _cmbGppNetwork.SelectedIndex == 1;
                string path = $"secp256r1|gpp|base58|{(isTest ? "testnet" : "mainnet")}|{CurrentAccountIndex}";

                string pubHex = await FetchPubKeyAsync(path);
                var (addr, pubB58) = TxBuilderGpp.DeriveTallyBoxIdentity(TallySafeCrypto.HexToBytes(pubHex), isTest);
                _txtGppMyAddr.Text = addr;
                AppendLog($"[GPP WALLET #{CurrentAccountIndex}] ({path}) -> {addr} (PubKeyB58: {pubB58})");
                return addr;
            }
            catch (Exception ex) { AppendLog($"[GPP WALLET ERR] {ex.Message}"); return ""; }
        }
        private async Task<string> ReadMySolAddressAsync()
        {
            try
            {
                bool isTest = _cmbSolNetwork.SelectedIndex == 1;
                string tag = _cmbSolCoin.Text.Trim().ToLowerInvariant();
                string net = isTest ? "testnet" : "mainnet";
                string path = tag == "sol"
                    ? $"ed25519|sol|base58|{net}|{CurrentAccountIndex}"
                    : $"ed25519|sol|base58|{net}|{CurrentAccountIndex}|{tag}";
                string pubHex = await FetchPubKeyAsync(path);
                string addr = TxBuilderSol.Base58Encode(TallySafeCrypto.HexToBytes(pubHex));
                _txtSolMyAddr.Text = addr;
                AppendLog($"[SOL WALLET #{CurrentAccountIndex}] ({path}) -> {addr}");
                return addr;
            }
            catch (Exception ex) { AppendLog($"[SOL WALLET ERR] {ex.Message}"); return ""; }
        }

        private async Task FetchMyEvmInfoAsync()
        {
            string coinUpper = _cmbEvmCoin.Text.ToUpperInvariant();
            bool isTest = _cmbEvmNetwork.SelectedIndex == 1;
            string netLabel = isTest ? "Testnet" : "Mainnet";

            string addr = _txtEvmMyAddr.Text.Trim();
            if (string.IsNullOrEmpty(addr))
            {
                if (!_client.IsOpen) { AppendLog($"[{coinUpper} {netLabel}] Paste an address or connect TallySafe first."); return; }
                addr = await ReadMyEvmAddressAsync();
                if (string.IsNullOrEmpty(addr)) return;
            }

            _btnEvmFetchInfo.Enabled = false;
            try
            {
                var (nonce, bal, fees) = await TallySafeBroadcaster.FetchEvmAccountAndFeesAsync(_cmbEvmCoin.Text, isTest, addr);
                _lastEvmFees = fees;
                _txtEvmNonce.Text = nonce.ToString();

                BigInteger balWei = new(bal * 1_000_000_000_000_000_000m);
                _lblEvmMyBal.Text = $"{bal:0.00000000} {coinUpper} ({balWei:N0} wei)";

                ApplySelectedEvmFeeTier();
                AppendLog($"[{coinUpper} {netLabel} INFO] {addr} -> Nonce: {nonce}, Balance: {bal:0.00000000} {coinUpper} ({balWei} wei) | Live Gas: Eco={fees.EcoMaxFee}g, Std={fees.StdMaxFee}g, Fast={fees.PriMaxFee}g");
            }
            catch (Exception ex) { AppendLog($"[{coinUpper} {netLabel} ERR] {ex.Message}"); }
            finally { _btnEvmFetchInfo.Enabled = true; }
        }
        private async Task FetchMyUtxoInfoAsync()
        {
            string coinUpper = _cmbUtxoCoin.Text.Trim().ToUpperInvariant();
            bool isTest = _cmbUtxoNetwork.SelectedIndex == 1;
            string netLabel = isTest ? "Testnet" : "Mainnet";

            string addr = string.IsNullOrWhiteSpace(_txtUtxoMyAddr.Text)
                ? await ReadMyUtxoAddressAsync()
                : _txtUtxoMyAddr.Text.Trim();
            if (string.IsNullOrEmpty(addr)) return;

            _btnUtxoFetchInfo.Enabled = false;
            try
            {
                var (allUtxos, totalAllSat, fees) = await TallySafeBroadcaster.FetchUtxosAndFeesAsync(_cmbUtxoCoin.Text, isTest, addr);
                _lastUtxoFees = fees;

                decimal totalCoin = (decimal)totalAllSat / 100_000_000m;
                _lblUtxoMyBal.Text = $"{totalCoin:0.00000000} {coinUpper} ({totalAllSat:N0} sat · {allUtxos.Count} UTXO)";

                AppendLog($"[{coinUpper} {netLabel} INFO] {addr} -> Total Unspent: {totalCoin:0.00000000} {coinUpper} ({totalAllSat} sat) across {allUtxos.Count} UTXO(s) | Live Rates: Eco={fees.Economy}, Std={fees.Standard}, Fast={fees.Priority} sat/vB");
                for (int i = 0; i < allUtxos.Count; i++)
                {
                    var u = allUtxos[i];
                    AppendLog($"   UTXO #{i + 1}: {u.TxId}:{u.Vout} -> {u.ValueSat} sat [{(u.Confirmed ? "Confirmed" : "Mempool")}]");
                }

                PopulateUtxoDropdowns(allUtxos);
                RecalculateUtxoFeeBox();

                if (allUtxos.Count == 0)
                {
                    AppendLog($"[{coinUpper} {netLabel} INFO] No UTXOs found for {addr}.{(isTest ? " Claim testnet coins from a faucet first." : "")}");
                }
            }
            catch (Exception ex) { AppendLog($"[{coinUpper} {netLabel} ERR] {ex.Message}"); }
            finally { _btnUtxoFetchInfo.Enabled = true; }
        }
        private async Task FetchMyGppInfoAsync()
        {
            string coinUpper = _cmbGppCoin.Text.Trim().ToUpperInvariant();
            bool isTest = _cmbGppNetwork.SelectedIndex == 1;
            string netLabel = isTest ? "Testnet" : "Mainnet";

            string addr = string.IsNullOrWhiteSpace(_txtGppMyAddr.Text)
                ? await ReadMyGppAddressAsync()
                : _txtGppMyAddr.Text.Trim();
            if (string.IsNullOrEmpty(addr)) return;

            _btnGppFetchInfo.Enabled = false;
            try
            {
                string graphFrom = GetSelectedGppGraphDomain(_cmbGppGraphFrom);
                string proto = (_cmbGppGraphFrom.SelectedItem as GppGraphInfo)?.Protocol ?? "https";
                string bal = await TallySafeBroadcaster.FetchGppBalanceAsync(graphFrom, addr, coinUpper, proto);
                _lblGppMyBal.Text = $"{bal} {coinUpper}";
                AppendLog($"[{coinUpper} {netLabel} INFO] {addr} on {graphFrom} -> Balance: {bal} {coinUpper}");
            }
            catch (Exception ex) { AppendLog($"[{coinUpper} {netLabel} ERR] {ex.Message}"); }
            finally { _btnGppFetchInfo.Enabled = true; }
        }
        private async Task FetchMySolInfoAsync()
        {
            string coinUpper = _cmbSolCoin.Text.Trim().ToUpperInvariant();
            bool isTest = _cmbSolNetwork.SelectedIndex == 1;
            string netLabel = isTest ? "Testnet" : "Mainnet";
            string tag = _cmbSolCoin.Text.Trim().ToLowerInvariant();

            string addr = string.IsNullOrWhiteSpace(_txtSolMyAddr.Text)
                ? await ReadMySolAddressAsync()
                : _txtSolMyAddr.Text.Trim();
            if (string.IsNullOrEmpty(addr)) return;

            _btnSolFetchInfo.Enabled = false;
            try
            {
                var (lamports, blockhash) = await TallySafeBroadcaster.FetchSolAccountAndBlockhashAsync(isTest, addr);
                decimal sol = (decimal)lamports / 1_000_000_000m;
                _txtSolBlockhash.Text = blockhash;

                if (TxBuilderSol.TryGetSplToken(tag, out var splToken))
                {
                    string mintB58 = isTest ? splToken.DevnetMintBase58 : splToken.MainnetMintBase58;
                    string srcAta = TxBuilderSol.DeriveAtaAddressBase58(addr, mintB58);
                    var (exists, rawUnits, uiStr) = await TallySafeBroadcaster.FetchSolSplTokenBalanceAsync(isTest, srcAta);

                    _lblSolMyBal.Text = $"{uiStr} {splToken.Label} | {sol:0.00000000} SOL";
                    AppendLog($"[{splToken.Label} SOLANA-{netLabel} INFO] {addr} -> {splToken.Label} ATA: {srcAta} ({(exists ? $"{uiStr} {splToken.Label} / {rawUnits} units" : "Not Initialized")}) | Native: {sol:0.00000000} SOL | Blockhash: {blockhash}");
                }
                else
                {
                    _lblSolMyBal.Text = $"{sol:0.00000000} SOL ({lamports:N0} lamports)";
                    AppendLog($"[SOL {netLabel} INFO] {addr} -> Balance: {sol:0.00000000} SOL ({lamports} lamports) | Blockhash: {blockhash}");
                }
            }
            catch (Exception ex) { AppendLog($"[{coinUpper} {netLabel} ERR] {ex.Message}"); }
            finally { _btnSolFetchInfo.Enabled = true; }
        }

        // =====================================================================
        // SIGN & BROADCAST FLOWS (EVM)
        // =====================================================================
        private async Task RunEvmSignFlowAsync()
        {
            try
            {
                bool isTest = _cmbEvmNetwork.SelectedIndex == 1;
                string coinUpper = _cmbEvmCoin.Text.ToUpperInvariant();
                decimal ethVal = decimal.Parse(_txtEvmValueEth.Text, CultureInfo.InvariantCulture);
                BigInteger valueWei = new(ethVal * 1_000_000_000_000_000_000m);
                BigInteger maxFeeWei = BigInteger.Parse(_txtEvmMaxFeeGwei.Text) * 1_000_000_000;
                BigInteger maxPrioWei = BigInteger.Parse(_txtEvmMaxPrioGwei.Text) * 1_000_000_000;
                BigInteger gasLimit = BigInteger.Parse(_txtEvmGasLimit.Text);

                TxRequestEvm req = new()
                {
                    CoinTag = _cmbEvmCoin.Text,
                    IsTestnet = isTest,
                    AccountIndex = CurrentAccountIndex,
                    ChainId = BigInteger.Parse(_txtEvmChainId.Text),
                    Nonce = BigInteger.Parse(_txtEvmNonce.Text),
                    ToAddress = _txtEvmTo.Text.Trim(),
                    ValueWei = valueWei,
                    MaxFeePerGasWei = maxFeeWei,
                    MaxPriorityFeePerGasWei = maxPrioWei,
                    GasLimit = gasLimit
                };

                string pubHex = await FetchPubKeyAsync(req.GetCurvePath());
                string waitResp = await _client.SendAndWaitAsync(req.ToWireFrame());
                AppendLog($"[EVM] Device state: {waitResp} -> Approve on TallySafe OLED [ACP]...");

                string sigFrame = await _client.WaitForUserApprovalAsync();
                var (_, _, sigB64) = TallySafeSerialClient.ParseFrame(sigFrame);
                if (sigB64.Equals("rejected", StringComparison.OrdinalIgnoreCase) || sigB64.StartsWith("err", StringComparison.OrdinalIgnoreCase))
                {
                    AppendLog($"[EVM] Device returned: {sigB64}");
                    return;
                }

                SignedResultEvm res = TxBuilderEvm.VerifyAndAssembleSignedTx(req, pubHex, sigB64);
                _txtEvmMyAddr.Text = res.SenderAddress;

                BigInteger worstFeeWei = maxFeeWei * gasLimit;
                decimal worstFeeCoin = (decimal)worstFeeWei / 1_000_000_000_000_000_000m;
                _lastEvmVerifySummary =
                    $"To={req.ToAddress} | Amt={ethVal:0.00000000} {coinUpper} ({valueWei} wei) | MaxFee={worstFeeCoin:0.00000000} {coinUpper} ({worstFeeWei} wei)";

                AppendLog("================ EVM VERIFIED OK ================");
                AppendLog($"Sender   : {res.SenderAddress}");
                AppendLog($"Check    : {_lastEvmVerifySummary}");
                AppendLog($"Sighash  : {res.SighashHex}");
                AppendLog($"yParity v: {res.YParity}");
                AppendLog($"TxHash   : {res.TxHashHex}");
                AppendLog($"RAW TX   : {res.RawSignedTxHex}");
                AppendLog("=================================================");

                _lastEvmRawTxHex = res.RawSignedTxHex;
                UpdateBroadcastButtonVisual(_btnEvmBroadcast, true, isTest);

            }
            catch (Exception ex) { AppendLog($"[EVM ERR] {ex.Message}"); }
        }
        private async Task RunUtxoSignFlowAsync()
        {
            try
            {
                var selectedUtxos = GetSelectedUtxos();
                if (selectedUtxos.Count == 0)
                {
                    AppendLog("[UTXO ERR] Select at least 1 unspent UTXO from In 1 / In 2 / In 3 first.");
                    return;
                }

                if (!TryParseCoinToSat(_txtUtxoOutSat.Text, out ulong outSat) || outSat == 0)
                {
                    AppendLog("[UTXO ERR] Invalid Send amount (enter up to 8 decimal places, e.g., 0.00030000).");
                    return;
                }

                if (!TryParseCoinToSat(_txtUtxoFeeSat.Text, out ulong feeSat) || feeSat == 0)
                {
                    AppendLog("[UTXO ERR] Invalid Fee amount (enter up to 8 decimal places, e.g., 0.00000141).");
                    return;
                }

                string coinUpper = _cmbUtxoCoin.Text.ToUpperInvariant();
                ulong totalIn = 0;
                List<TxInputUtxo> inputs = new();

                foreach (var u in selectedUtxos)
                {
                    totalIn += u.ValueSat;
                    inputs.Add(new TxInputUtxo
                    {
                        TxIdHex = u.TxId,
                        Vout = u.Vout,
                        AmountSat = u.ValueSat
                    });
                }

                if (totalIn < outSat + feeSat)
                {
                    AppendLog($"[UTXO ERR] Selected inputs ({totalIn} sat) are less than Send ({outSat}) + Fee ({feeSat}) = {outSat + feeSat} sat.");
                    return;
                }

                TxRequestUtxo req = new()
                {
                    CoinTag = _cmbUtxoCoin.Text,
                    IsTestnet = _cmbUtxoNetwork.SelectedIndex == 1,
                    AccountIndex = CurrentAccountIndex,
                    Inputs = inputs,
                    ToAddress = _txtUtxoTo.Text.Trim(),
                    OutSat = outSat,
                    FeeSat = feeSat
                };

                string pubHex = await FetchPubKeyAsync(req.GetCurvePath());
                string waitResp = await _client.SendAndWaitAsync(req.ToWireFrame(isAcousticTonChannel: false));
                AppendLog($"[UTXO] Device state: {waitResp} -> Approve on TallySafe OLED [ACP]...");

                string sigFrame = await _client.WaitForUserApprovalAsync();
                var (_, _, sigB64Csv) = TallySafeSerialClient.ParseFrame(sigFrame);
                if (sigB64Csv.Equals("rejected", StringComparison.OrdinalIgnoreCase) || sigB64Csv.StartsWith("err", StringComparison.OrdinalIgnoreCase))
                {
                    AppendLog($"[UTXO] Device returned: {sigB64Csv}");
                    return;
                }

                SignedResultUtxo res = TxBuilderUtxo.VerifyAndAssembleSignedTx(req, pubHex, sigB64Csv);
                _txtUtxoMyAddr.Text = res.SelfAddress;

                ulong effectiveFeeSat = totalIn - outSat - res.ChangeSat;
                decimal outCoin = (decimal)outSat / 100_000_000m;
                decimal feeCoin = (decimal)effectiveFeeSat / 100_000_000m;
                decimal chgCoin = (decimal)res.ChangeSat / 100_000_000m;

                _lastUtxoVerifySummary =
                    $"To={req.ToAddress} | Amt={outCoin:0.00000000} {coinUpper} ({outSat} sat) | EffFee={feeCoin:0.00000000} {coinUpper} ({effectiveFeeSat} sat) | Change={chgCoin:0.00000000} {coinUpper} ({res.ChangeSat} sat)";

                AppendLog("================ UTXO VERIFIED OK ================");
                AppendLog($"Self Addr : {res.SelfAddress}");
                AppendLog($"Check     : {_lastUtxoVerifySummary}");
                AppendLog($"TxId      : {res.TxIdHex}");
                AppendLog($"RAW TX    : {res.RawSignedTxHex}");
                AppendLog("==================================================");

                _lastUtxoRawTxHex = res.RawSignedTxHex;
                UpdateBroadcastButtonVisual(_btnUtxoBroadcast, true, req.IsTestnet);

            }
            catch (Exception ex) { AppendLog($"[UTXO ERR] {ex.Message}"); }
        }
        private async Task RunGppSignFlowAsync()
        {
            try
            {
                bool isTest = _cmbGppNetwork.SelectedIndex == 1;
                TxRequestGpp req = new()
                {
                    CoinTag = _cmbGppCoin.Text,
                    IsTestnet = isTest,
                    AccountIndex = CurrentAccountIndex,

                    GraphFrom = GetSelectedGppGraphDomain(_cmbGppGraphFrom),
                    GraphTo = GetSelectedGppGraphDomain(_cmbGppGraphTo),

                    WalletTo = _txtGppWalletTo.Text.Trim(),
                    Amount = decimal.Parse(_txtGppAmount.Text, CultureInfo.InvariantCulture),
                    OrderId = _txtGppOrderId.Text.Trim()
                };

                string pubHex = await FetchPubKeyAsync(req.GetBaseCurvePath());
                string waitResp = await _client.SendAndWaitAsync(req.ToWireFrame());
                AppendLog($"[GPP] Device state: {waitResp} -> Approve on TallySafe OLED [ACP]...");

                string sigFrame = await _client.WaitForUserApprovalAsync();
                var (_, _, sigB64) = TallySafeSerialClient.ParseFrame(sigFrame);
                if (sigB64.Equals("rejected", StringComparison.OrdinalIgnoreCase) || sigB64.StartsWith("err", StringComparison.OrdinalIgnoreCase))
                {
                    AppendLog($"[GPP] Device returned: {sigB64}");
                    return;
                }

                SignedResultGpp res = TxBuilderGpp.VerifyAndAssembleSignedTx(req, pubHex, sigB64);
                _txtGppMyAddr.Text = res.SenderAddress;
                AppendLog("================ GPP VERIFIED OK =================");
                AppendLog($"Sender   : {res.SenderAddress}");
                AppendLog($"PubKeyB58: {res.PublicKeyB58Compressed}");
                AppendLog($"Sighash  : {res.SighashHex}");
                AppendLog($"ORDER CSV: {res.BroadcastOrderCsv}");
                AppendLog("==================================================");

                _lastGppOrderCsv = res.BroadcastOrderCsv;
                UpdateBroadcastButtonVisual(_btnGppBroadcast, true, isTest);
            }
            catch (Exception ex) { AppendLog($"[GPP ERR] {ex.Message}"); }
        }
        private async Task RunSolSignFlowAsync()
        {
            _btnSolSign.Enabled = false;
            try
            {
                bool isTest = _cmbSolNetwork.SelectedIndex == 1;
                string netLabel = isTest ? "Testnet" : "Mainnet";
                string tag = _cmbSolCoin.Text.Trim().ToLowerInvariant();
                string sym = tag.ToUpperInvariant();
                bool isSpl = TxBuilderSol.TryGetSplToken(tag, out var splToken);

                string net = isTest ? "testnet" : "mainnet";
                string pubPath = tag == "sol"
                    ? $"ed25519|sol|base58|{net}|{CurrentAccountIndex}"
                    : $"ed25519|sol|base58|{net}|{CurrentAccountIndex}|{tag}";

                AppendLog($"[{sym} STEP 1/5] Reading Ed25519 public key ({pubPath})...");
                string pubHex = await FetchPubKeyAsync(pubPath);
                string myAddr = TxBuilderSol.Base58Encode(TallySafeCrypto.HexToBytes(pubHex));
                _txtSolMyAddr.Text = myAddr;

                string toAddr = _txtSolTo.Text.Trim();
                decimal amtVal = decimal.Parse(_txtSolAmount.Text.Trim(), CultureInfo.InvariantCulture);
                ulong feeLamports = ulong.Parse(_txtSolFeeLamports.Text.Trim());
                ulong rawAmount;

                if (isSpl)
                {
                    string mintB58 = isTest ? splToken.DevnetMintBase58 : splToken.MainnetMintBase58;
                    string dstAta = TxBuilderSol.DeriveAtaAddressBase58(toAddr, mintB58);

                    AppendLog($"[{sym} STEP 2/5] Checking recipient {sym} ATA ({dstAta}) on {netLabel}...");
                    var (dstExists, _, _) = await TallySafeBroadcaster.FetchSolSplTokenBalanceAsync(isTest, dstAta);

                    if (dstExists)
                    {
                        AppendLog($"[{sym} STEP 2/5] Recipient ATA is active -> Standard 5,000-lamport transfer.");
                        if (feeLamports >= TxBuilderSol.AtaRentLamports)
                        {
                            feeLamports = 5000UL;
                            _txtSolFeeLamports.Text = "5000";
                            UpdateSolDualPreview();
                        }
                    }
                    else
                    {
                        if (!_cachedQuotes.TryGetValue("sol", out var solQuote) || solQuote.PriceUsdt <= 0m)
                        {
                            AppendLog($"[{sym} ERR] Brand-new recipient wallet requires an active SOL exchange rate to calculate ATA activation deduction. Click [Fetch] first.");
                            return;
                        }

                        decimal solRate = (tag == "usdc" && solQuote.PriceUsdc > 0m) ? solQuote.PriceUsdc : solQuote.PriceUsdt;
                        if (solRate <= 0m)
                        {
                            AppendLog($"[{sym} ERR] Invalid cached SOL/{sym} exchange rate (0). Click [Fetch] first.");
                            return;
                        }

                        decimal rentSol = (decimal)TxBuilderSol.AtaRentLamports / 1_000_000_000m;
                        decimal deductToken = Math.Round(rentSol * solRate, splToken.Decimals);
                        ulong newFeeLamports = 5000UL + TxBuilderSol.AtaRentLamports;

                        AppendLog($"[{sym} STEP 2/5] Brand-new recipient wallet detected (ATA not initialized). Waiting for user confirmation...");

                        if (amtVal <= deductToken)
                        {
                            AppendLog($"[{sym} ERR] Transfer amount ({amtVal:0.000000} {sym}) is too small to cover ~{deductToken:0.000000} {sym} ({rentSol:0.00000000} SOL) activation cost.");
                            return;
                        }

                        var choice = MessageBox.Show(
                            $"Recipient {sym} wallet is not activated yet.\n\n" +
                            $"Deduct ~{deductToken:0.000000} {sym} ({rentSol:0.00000000} SOL) for activation?\n" +
                            $"  • Net Send: {(amtVal - deductToken):0.000000} {sym}\n" +
                            $"  • Total Fee: {((decimal)newFeeLamports / 1_000_000_000m):0.00000000} SOL (@)",
                            $"{sym} Activation Required",
                            MessageBoxButtons.YesNo,
                            MessageBoxIcon.Warning);

                        if (choice != DialogResult.Yes)
                        {
                            AppendLog($"[{sym}] Cancelled by user (recipient ATA not initialized).");
                            return;
                        }

                        amtVal -= deductToken;
                        feeLamports = newFeeLamports;
                        _txtSolFeeLamports.Text = feeLamports.ToString();
                        UpdateSolDualPreview(overrideAmt: amtVal);
                    }

                    decimal scale = 1m;
                    for (int i = 0; i < splToken.Decimals; i++) scale *= 10m;
                    rawAmount = (ulong)Math.Round(amtVal * scale);
                }
                else
                {
                    AppendLog($"[SOL STEP 2/5] Preparing native SOL transfer ({amtVal:0.00000000} SOL)...");
                    rawAmount = (ulong)Math.Round(amtVal * 1_000_000_000m);
                }

                AppendLog($"[{sym} STEP 3/5] Fetching fresh finalized blockhash from {netLabel}...");
                var (_, freshBh) = await TallySafeBroadcaster.FetchSolAccountAndBlockhashAsync(isTest, myAddr);
                _txtSolBlockhash.Text = freshBh;

                TxRequestSol req = new()
                {
                    CoinTag = tag,
                    IsTestnet = isTest,
                    AccountIndex = CurrentAccountIndex,
                    ToAddressBase58 = toAddr,
                    RawAmount = rawAmount,
                    FeeLamports = feeLamports,
                    RecentBlockhashBase58 = freshBh
                };

                AppendLog($"[{sym} STEP 4/5] Sending transaction to TallySafe...");
                string waitResp = await _client.SendAndWaitAsync(req.ToWireFrame());
                AppendLog($"[{sym} STEP 4/5] Device state: {waitResp} -> Inspect OLED & press [ACP] on TallySafe...");

                string sigFrame = await _client.WaitForUserApprovalAsync();
                var (_, _, sigPayload) = TallySafeSerialClient.ParseFrame(sigFrame);

                if (sigPayload.Equals("rejected", StringComparison.OrdinalIgnoreCase) || sigPayload.StartsWith("err", StringComparison.OrdinalIgnoreCase))
                {
                    AppendLog($"[{sym}] Device returned: {sigPayload}");
                    return;
                }

                AppendLog($"[{sym} STEP 5/5] Verifying Ed25519 signature & assembling wire transaction...");
                SignedResultSol res = TxBuilderSol.VerifyAndAssembleSignedTx(req, pubHex, sigPayload);

                AppendLog($"================ {res.CoinLabel} VERIFIED OK ================");
                AppendLog($"Sender   : {res.SenderAddressBase58}");
                if (isSpl)
                {
                    AppendLog($"Src ATA  : {res.SourceAtaBase58}");
                    AppendLog($"Dst ATA  : {res.DestAtaBase58}");
                    AppendLog($"Amount   : {amtVal:0.000000} {res.CoinLabel} ({rawAmount} units)");
                }
                else
                {
                    AppendLog($"To       : {req.ToAddressBase58}");
                    AppendLog($"Amount   : {amtVal:0.00000000} SOL ({rawAmount} lamports)");
                }
                AppendLog($"Fee      : {feeLamports} lamports{(feeLamports >= TxBuilderSol.AtaRentLamports ? " [@ ATA Init]" : "")}");
                AppendLog($"Sig (B58): {res.SignatureBase58}");
                AppendLog($"RAW TX64 : {res.RawSignedTxBase64}");
                AppendLog("=================================================");

                _lastSolRawTxBase64 = res.RawSignedTxBase64;
                UpdateBroadcastButtonVisual(_btnSolBroadcast, true, isTest);

            }
            catch (Exception ex) { AppendLog($"[SOL ERR] {ex.Message}"); }
            finally { _btnSolSign.Enabled = _client.IsOpen; }
        }

        private async Task BroadcastLastEvmAsync()
        {
            if (string.IsNullOrWhiteSpace(_lastEvmRawTxHex)) return;
            _btnEvmBroadcast.Enabled = false;
            try
            {
                if (!string.IsNullOrEmpty(_lastEvmVerifySummary))
                    AppendLog($"[EVM PRE-BROADCAST CHECK] {_lastEvmVerifySummary}");

                bool isTest = _cmbEvmNetwork.SelectedIndex == 1;
                BroadcastResult b = await TallySafeBroadcaster.BroadcastEvmAsync(_cmbEvmCoin.Text, isTest, _lastEvmRawTxHex);
                AppendLog($"[EVM BROADCAST] Endpoint: {b.EndpointUsed}");
                AppendLog(b.Success ? $"[EVM BROADCAST OK] TxHash: {b.TxIdOrResponse}" : $"[EVM BROADCAST FAIL] {b.TxIdOrResponse}");
            }
            catch (Exception ex) { AppendLog($"[EVM BROADCAST ERR] {ex.Message}"); }
            finally { UpdateBroadcastButtonVisual(_btnEvmBroadcast, !string.IsNullOrWhiteSpace(_lastEvmRawTxHex), _cmbEvmNetwork.SelectedIndex == 1); }

        }
        private async Task BroadcastLastUtxoAsync()
        {
            if (string.IsNullOrWhiteSpace(_lastUtxoRawTxHex)) return;
            _btnUtxoBroadcast.Enabled = false;
            try
            {
                if (!string.IsNullOrEmpty(_lastUtxoVerifySummary))
                    AppendLog($"[UTXO PRE-BROADCAST CHECK] {_lastUtxoVerifySummary}");

                bool isTest = _cmbUtxoNetwork.SelectedIndex == 1;
                BroadcastResult b = await TallySafeBroadcaster.BroadcastUtxoAsync(_cmbUtxoCoin.Text, isTest, _lastUtxoRawTxHex);
                AppendLog($"[UTXO BROADCAST] Endpoint: {b.EndpointUsed}");
                AppendLog(b.Success ? $"[UTXO BROADCAST OK] TxId: {b.TxIdOrResponse}" : $"[UTXO BROADCAST FAIL] {b.TxIdOrResponse}");
            }
            catch (Exception ex) { AppendLog($"[UTXO BROADCAST ERR] {ex.Message}"); }
            finally { UpdateBroadcastButtonVisual(_btnUtxoBroadcast, !string.IsNullOrWhiteSpace(_lastUtxoRawTxHex), _cmbUtxoNetwork.SelectedIndex == 1); }

        }
        private async Task BroadcastLastGppAsync()
        {
            if (string.IsNullOrWhiteSpace(_lastGppOrderCsv)) return;
            _btnGppBroadcast.Enabled = false;
            try
            {
                bool isTest = _cmbGppNetwork.SelectedIndex == 1;
                var selGraph = _cmbGppGraphFrom.SelectedItem as GppGraphInfo;
                string proto = selGraph?.Protocol ?? "https";
                BroadcastResult b = await TallySafeBroadcaster.BroadcastGppAsync(_lastGppOrderCsv, isTest, proto, selGraph?.OdsHost);
                AppendLog($"[GPP BROADCAST] Endpoint: {b.EndpointUsed}");
                AppendLog(b.Success ? $"[GPP BROADCAST OK] {b.TxIdOrResponse}" : $"[GPP BROADCAST FAIL] {b.TxIdOrResponse}");
            }
            catch (Exception ex) { AppendLog($"[GPP BROADCAST ERR] {ex.Message}"); }
            finally { UpdateBroadcastButtonVisual(_btnGppBroadcast, !string.IsNullOrWhiteSpace(_lastGppOrderCsv), _cmbGppNetwork.SelectedIndex == 1); }
        }
        private async Task BroadcastLastSolAsync()
        {
            if (string.IsNullOrWhiteSpace(_lastSolRawTxBase64)) return;
            _btnSolBroadcast.Enabled = false;
            try
            {
                bool isTest = _cmbSolNetwork.SelectedIndex == 1;
                BroadcastResult b = await TallySafeBroadcaster.BroadcastSolAsync(isTest, _lastSolRawTxBase64);
                AppendLog($"[SOL BROADCAST] Endpoint: {b.EndpointUsed}");
                AppendLog(b.Success ? $"[SOL BROADCAST OK] TxSig: {b.TxIdOrResponse}" : $"[SOL BROADCAST FAIL] {b.TxIdOrResponse}");
            }
            catch (Exception ex) { AppendLog($"[SOL BROADCAST ERR] {ex.Message}"); }
            finally { UpdateBroadcastButtonVisual(_btnSolBroadcast, !string.IsNullOrWhiteSpace(_lastSolRawTxBase64), _cmbSolNetwork.SelectedIndex == 1); }
        }

        // ZKP - nnmod251
        private string GetZklCurvePath()
        {
            bool isTest = _cmbZklNetwork.SelectedIndex == 1;
            string coin = _cmbZklCoin.Text.Trim().ToLowerInvariant();
            return $"nnmod251|{coin}|zklock168|{(isTest ? "testnet" : "mainnet")}|{CurrentAccountIndex}";
        }
        private void UpdateZklPreview()
        {
            if (_lblZklDualSummary == null) return;
            bool isTest = _cmbZklNetwork.SelectedIndex == 1;
            string chainStr = isTest ? "test (testnet)" : "main (mainnet)";
            _lblZklDualSummary.Text =
                $"OLED -> Coin: AZM | Chain: {chainStr} | Acct #{CurrentAccountIndex} | Session #{(uint)_numZklSession.Value} | Fee: 0.00000000";
        }

        private async Task ReadMyZklLockAsync()
        {
            try
            {
                TxRequestZkl req = new()
                {
                    CoinTag = _cmbZklCoin.Text,
                    IsTestnet = _cmbZklNetwork.SelectedIndex == 1,
                    AccountIndex = CurrentAccountIndex,
                    SessionIndex = (uint)_numZklSession.Value
                };

                string resp = await _client.SendAndWaitAsync(req.ToPubLockWireFrame());
                var (cmd, _, payload) = TallySafeSerialClient.ParseFrame(resp);
                if (cmd != "publock" || payload.StartsWith("err", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException($"Failed to read session lock: {resp}");

                string lockHex = TxBuilderZkl.ParsePubLockPayload(payload, out uint echoedSess);
                _txtZklMyLock.Text = lockHex;
                AppendLog($"[ZKL LOCK #{req.AccountIndex} S#{echoedSess}] ({req.GetCurvePath()}) -> {lockHex}");
            }
            catch (Exception ex) { AppendLog($"[ZKL LOCK ERR] {ex.Message}"); }
        }

        private async Task RunZklSignFlowAsync()
        {
            _btnZklSign.Enabled = false;
            try
            {
                if (!decimal.TryParse(_txtZklAmount.Text.Trim(), NumberStyles.Any, CultureInfo.InvariantCulture, out decimal amtVal) || amtVal <= 0m)
                {
                    AppendLog("[ZKL ERR] Enter a valid AZM amount greater than zero.");
                    return;
                }

                TxRequestZkl req = new()
                {
                    CoinTag = _cmbZklCoin.Text,
                    IsTestnet = _cmbZklNetwork.SelectedIndex == 1,
                    AccountIndex = CurrentAccountIndex,
                    SessionIndex = (uint)_numZklSession.Value,
                    ToAddress = _txtZklTo.Text.Trim(),
                    Amount = amtVal
                };

                // 1. Ensure current session lock A_n is read
                string spentLock = _txtZklMyLock.Text.Trim();
                if (spentLock.Length != 64)
                {
                    string lockResp = await _client.SendAndWaitAsync(req.ToPubLockWireFrame(req.SessionIndex));
                    var (lCmd, _, lPayload) = TallySafeSerialClient.ParseFrame(lockResp);
                    if (lCmd != "publock" || lPayload.StartsWith("err", StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException($"Failed to read lock A_{req.SessionIndex}: {lockResp}");
                    spentLock = TxBuilderZkl.ParsePubLockPayload(lPayload, out _);
                    _txtZklMyLock.Text = spentLock;
                }

                // 2. Pre-derive next rotated change lock A_{n+1}
                string nextResp = await _client.SendAndWaitAsync(req.ToPubLockWireFrame(req.SessionIndex + 1));
                var (nCmd, _, nPayload) = TallySafeSerialClient.ParseFrame(nextResp);
                if (nCmd != "publock" || nPayload.StartsWith("err", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException($"Failed to derive next lock A_{req.SessionIndex + 1}: {nextResp}");
                string nextLock = TxBuilderZkl.ParsePubLockPayload(nPayload, out _);

                // 3. Request user approval [ACP] on TallySafe OLED to sign spend
                string waitResp = await _client.SendAndWaitAsync(req.ToSignWireFrame());
                AppendLog($"[ZKL] Device state: {waitResp} -> Approve on TallySafe OLED [ACP]...");

                string sigFrame = await _client.WaitForUserApprovalAsync();
                var (_, _, sigB64) = TallySafeSerialClient.ParseFrame(sigFrame);
                if (sigB64.Equals("rejected", StringComparison.OrdinalIgnoreCase) || sigB64.StartsWith("err", StringComparison.OrdinalIgnoreCase))
                {
                    AppendLog($"[ZKL] Device returned: {sigB64}");
                    return;
                }

                SignedResultZkl res = TxBuilderZkl.AssembleSignedSpend(req, spentLock, nextLock, sigB64);

                AppendLog("================ AZM ZK-LOCK VERIFIED ================");
                AppendLog($"Path          : {res.CurvePath}");
                AppendLog($"Account / Sess: #{res.AccountIndex} | Burned Session #{res.BurnedSessionIndex} -> Next #{res.BurnedSessionIndex + 1}");
                AppendLog($"Spent Lock A_n: {res.SpentLockHex}");
                AppendLog($"Next Lock A_n1: {res.NextChangeLockHex}");
                AppendLog($"Tx Digest (x) : {res.TxDigestHex}");
                AppendLog($"the_sign (B64): {res.SignatureBase64}");
                AppendLog($"the_sign (Hex): {res.SignatureHex}");
                AppendLog("======================================================");
            }
            catch (Exception ex) { AppendLog($"[ZKL ERR] {ex.Message}"); }
            finally { _btnZklSign.Enabled = _client.IsOpen; }
        }

        // =====================================================================
        // FREE SIGN (OFFLINE TIMESTAMPED ATTESTATION & XML EXPORT)
        // =====================================================================
        private TxRequestGeneral BuildCurrentGeneralRequest()
        {
            return new TxRequestGeneral
            {
                Curve = _cmbGenCurve.Text,
                IsTestnet = _cmbGenNetwork.SelectedIndex == 1,
                AccountIndex = CurrentAccountIndex,
                RawText = _txtGenInput.Text,
                TimestampUtc = _txtGenTimestamp.Text.Trim(),
                SendSha256Only = _chkGenSha256Only.Checked
            };
        }

        private void UpdateGeneralPreview()
        {
            if (_txtGenSha256 == null) return;
            var req = BuildCurrentGeneralRequest();
            _txtGenSha256.Text = req.ComputeSha256Hex();
        }

        private async Task<string> ReadMyGeneralPubKeyAsync()
        {
            try
            {
                var req = BuildCurrentGeneralRequest();
                string path = req.GetCurvePath();
                string pubHex = await FetchPubKeyAsync(path);
                _txtGenPubKey.Text = pubHex;
                AppendLog($"[FREE SIGN PUBKEY #{CurrentAccountIndex}] ({path}) -> {pubHex}");
                return pubHex;
            }
            catch (Exception ex)
            {
                AppendLog($"[FREE SIGN PUBKEY ERR] {ex.Message}");
                return "";
            }
        }

        private void PopulateVerifyTabFromResult(SignedResultGeneral res)
        {
            if (_cmbVerCurve.Items.Contains(res.Curve))
                _cmbVerCurve.SelectedItem = res.Curve;
            _cmbVerNetwork.SelectedIndex = res.IsTestnet ? 1 : 0;

            ApplyEnvironmentTint(_cmbVerNetwork, res.IsTestnet);
            ApplyEnvironmentTint(_txtVerPubKey, res.IsTestnet);

            _txtVerPubKey.Text = res.PublicKeyHex;
            _txtVerTimestamp.Text = res.TimestampUtc;
            _txtVerInput.Text = res.MessageText;
            _txtVerSha256.Text = res.Sha256Hex;
            _txtVerSigB64.Text = res.SignatureBase64;
            _chkVerSha256Only.Checked = res.SignedSha256Only;
        }

        private async Task RunGeneralSignFlowAsync()
        {
            _btnGenSign.Enabled = false;
            try
            {
                if (string.IsNullOrWhiteSpace(_txtGenTimestamp.Text))
                    _txtGenTimestamp.Text = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss 'UTC'");

                var req = BuildCurrentGeneralRequest();
                string pubHex = string.IsNullOrWhiteSpace(_txtGenPubKey.Text)
                    ? await ReadMyGeneralPubKeyAsync()
                    : _txtGenPubKey.Text.Trim();
                if (string.IsNullOrEmpty(pubHex)) return;

                string waitResp = await _client.SendAndWaitAsync(req.ToWireFrame());
                AppendLog($"[FREE SIGN] Device state: {waitResp} -> Inspect TallySafe OLED & press [ACP]...");

                string sigFrame = await _client.WaitForUserApprovalAsync();
                var (_, _, sigB64) = TallySafeSerialClient.ParseFrame(sigFrame);
                if (sigB64.Equals("rejected", StringComparison.OrdinalIgnoreCase) || sigB64.StartsWith("err", StringComparison.OrdinalIgnoreCase))
                {
                    AppendLog($"[FREE SIGN] Device returned: {sigB64}");
                    return;
                }

                SignedResultGeneral res = TxBuilderGeneral.VerifyAndAssemble(req, pubHex, sigB64);
                _lastGenSigned = res;
                UpdateBroadcastButtonVisual(_btnGenExportXml, true, req.IsTestnet);

                AppendLog("============== FREE SIGN VERIFIED OK ==============");
                AppendLog($"Path       : {res.CurvePath}");
                AppendLog($"Public Key : {res.PublicKeyHex}");
                AppendLog($"Timestamp  : {res.TimestampUtc}");
                AppendLog($"SHA-256    : {res.Sha256Hex}");
                AppendLog($"Signed Mode: {(res.SignedSha256Only ? "SHA-256 Digest Only" : "Full Stamped Text")}");
                AppendLog($"Sig (B64)  : {res.SignatureBase64}");
                AppendLog("===================================================");
            }
            catch (Exception ex) { AppendLog($"[FREE SIGN ERR] {ex.Message}"); }
            finally { _btnGenSign.Enabled = _client.IsOpen; }
        }

        private void ExportLastGeneralXml()
        {
            if (_lastGenSigned == null) return;
            using SaveFileDialog sfd = new()
            {
                Title = "Export TallySafe Signed Attestation XML",
                Filter = "TallySafe Attestation XML (*.xml)|*.xml|All Files (*.*)|*.*",
                FileName = $"tallysafe_sign_{_lastGenSigned.Curve}_{DateTime.UtcNow:yyyyMMdd_HHmmss}.xml"
            };
            if (sfd.ShowDialog() != DialogResult.OK) return;

            try
            {
                TxBuilderGeneral.SaveAttestationXml(sfd.FileName, _lastGenSigned);
                AppendLog($"[FREE SIGN EXPORT] Saved attestation XML -> {sfd.FileName}");
            }
            catch (Exception ex) { AppendLog($"[FREE SIGN EXPORT ERR] {ex.Message}"); }
        }

        // =====================================================================
        // FREE VERIFY (OFFLINE XML IMPORT + HOST & HARDWARE OLED VERDICT)
        // =====================================================================
        private void ImportGeneralVerifyXml()
        {
            using OpenFileDialog ofd = new()
            {
                Title = "Import TallySafe Signed Attestation XML",
                Filter = "TallySafe Attestation XML (*.xml)|*.xml|All Files (*.*)|*.*"
            };
            if (ofd.ShowDialog() != DialogResult.OK) return;

            try
            {
                SignedResultGeneral loaded = TxBuilderGeneral.LoadAttestationXml(ofd.FileName);
                PopulateVerifyTabFromResult(loaded);
                AppendLog($"[FREE VERIFY IMPORT] Loaded attestation XML <- {ofd.FileName}");
            }
            catch (Exception ex) { AppendLog($"[FREE VERIFY IMPORT ERR] {ex.Message}"); }
        }

        private async Task RunGeneralVerifyFlowAsync()
        {
            _btnVerExecute.Enabled = false;
            try
            {
                string curve = _cmbVerCurve.Text.Trim().ToLowerInvariant();
                string pubHex = _txtVerPubKey.Text.Trim();
                string sigB64 = _txtVerSigB64.Text.Trim();
                string stamp = _txtVerTimestamp.Text.Trim();

                if (string.IsNullOrEmpty(pubHex) || string.IsNullOrEmpty(sigB64))
                {
                    AppendLog("[FREE VERIFY ERR] Import a signed XML file first.");
                    return;
                }

                bool hostValid = TxBuilderGeneral.VerifyDetached(
                    curve, pubHex, sigB64, _txtVerInput.Text, stamp, _chkVerSha256Only.Checked,
                    out string shaHex, out string wirePayload);

                AppendLog("============== FREE VERIFY RESULT ===============");
                AppendLog($"Curve      : {curve}");
                AppendLog($"Public Key : {pubHex}");
                AppendLog($"Timestamp  : {(string.IsNullOrEmpty(stamp) ? "(none)" : stamp)}");
                AppendLog($"SHA-256    : {shaHex}");
                AppendLog($"Mode       : {(_chkVerSha256Only.Checked ? "SHA-256 Digest Only" : "Full Stamped Text")}");
                AppendLog($"Host Check : {(hostValid ? "VALID OK" : "INVALID SIGNATURE")}");

                if (_client.IsOpen)
                {
                    if (wirePayload.Contains('#') || wirePayload.Contains('\r') || wirePayload.Contains('\n'))
                    {
                        AppendLog("Device OLED: Skipped (payload contains '#' or newline; sign as SHA-256 digest for hardware verify~).");
                    }
                    else
                    {
                        string waitResp = await _client.SendAndWaitAsync($"verify~{curve}~{pubHex}|{sigB64}|{wirePayload}#");
                        var (_, _, waitPayload) = TallySafeSerialClient.ParseFrame(waitResp);
                        if (waitPayload.Equals("waiting", StringComparison.OrdinalIgnoreCase))
                        {
                            AppendLog($"[FREE VERIFY] Device state: {waitResp} -> Inspect 'Sign Check' on TallySafe OLED & press [OK]...");
                            string finalFrame = await _client.WaitForUserApprovalAsync();
                            AppendLog($"Device OLED: {finalFrame}");
                        }
                        else
                        {
                            AppendLog($"Device OLED: {waitResp}");
                        }
                    }
                }
                else
                {
                    AppendLog("Device OLED: Offline (connect & unlock TallySafe for hardware 'Sign Check' OLED verification).");
                }
                AppendLog("=================================================");
            }
            catch (Exception ex) { AppendLog($"[FREE VERIFY ERR] {ex.Message}"); }
            finally { _btnVerExecute.Enabled = true; }
        }


        private void RefreshComPorts()
        {
            _cmbPorts.Items.Clear();

            if (_cmbTransport.SelectedIndex == 0)
            {
                var hids = TallySafeSerialClient.EnumerateTallySafeHidDevices();
                AppendLog($"[HID SCAN] Found {hids.Count} TallySafe/TallyGate Custom HID interface(s).");

                for (int i = 0; i < hids.Count; i++)
                {
                    _cmbPorts.Items.Add($"HID #{i + 1}");
                }

                if (_cmbPorts.Items.Count > 0) _cmbPorts.SelectedIndex = 0;
            }
            else
            {
                _cmbPorts.Items.AddRange(SerialPort.GetPortNames());
                if (_cmbPorts.Items.Count > 0) _cmbPorts.SelectedIndex = 0;
            }
        }


        private void SetConnectedUi(bool connected)
        {
            _btnConnect.Text = connected ? "Disconnect" : "Connect";
            _cmbTransport.Enabled = !connected;

            bool isCom = (_cmbTransport.SelectedIndex == 1);
            _cmbPorts.Enabled = !connected;
            _cmbBaud.Enabled = !connected && isCom;

            _btnPing.Enabled = connected;
            _btnHuid.Enabled = connected;

            _btnEvmReadAddr.Enabled = connected;
            _btnEvmFetchInfo.Enabled = connected;
            _btnEvmSign.Enabled = connected;

            _btnUtxoReadAddr.Enabled = connected;
            _btnUtxoFetchInfo.Enabled = connected;
            _btnUtxoSign.Enabled = connected;

            _btnGppReadAddr.Enabled = connected;
            _btnGppFetchInfo.Enabled = connected;
            _btnGppSign.Enabled = connected;

            _btnSolReadAddr.Enabled = connected;
            _btnSolFetchInfo.Enabled = connected;
            _btnSolSign.Enabled = connected;

            _btnZklReadLock.Enabled = connected;
            _btnZklSign.Enabled = connected;

            _btnGenReadPub.Enabled = connected;
            _btnGenSign.Enabled = connected;

        }

        private void AppendLog(string line)
        {
            _txtOutput.AppendText($"{DateTime.Now:HH:mm:ss}  {line}{Environment.NewLine}");
        }
        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            _client.Dispose();
            base.OnFormClosed(e);
        }
    }
}
