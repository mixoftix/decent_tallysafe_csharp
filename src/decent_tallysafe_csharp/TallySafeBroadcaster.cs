using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using static System.Net.WebRequestMethods;
using static System.Windows.Forms.VisualStyles.VisualStyleElement.Tab;

namespace decent_tallysafe_csharp
{

    public sealed class CoinExchangeQuote
    {
        public string Symbol { get; init; } = "";
        public string Source { get; init; } = "";
        public decimal PriceUsdt { get; init; }
        public decimal PriceUsdc { get; init; }
        public DateTime UpdatedAt { get; init; } = DateTime.Now;
    }
    public sealed class BroadcastResult
    {
        public bool Success { get; init; }
        public string TxIdOrResponse { get; init; } = "";
        public string EndpointUsed { get; init; } = "";
    }

    public enum FeeTier
    {
        Economy = 0,
        Standard = 1,
        Priority = 2
    }

    public sealed class EvmFeeRatesGwei
    {
        public decimal EcoMaxFee { get; init; }
        public decimal EcoPrioFee { get; init; }
        public decimal StdMaxFee { get; init; }
        public decimal StdPrioFee { get; init; }
        public decimal PriMaxFee { get; init; }
        public decimal PriPrioFee { get; init; }
    }
    public sealed class UtxoItemInfo
    {
        public string TxId { get; init; } = "";
        public uint Vout { get; init; }
        public ulong ValueSat { get; init; }
        public bool Confirmed { get; init; }
        public string ToWireToken() => $"{TxId}:{Vout}:{ValueSat}";
    }
    public sealed class UtxoFeeRatesSatPerVB
    {
        public ulong Economy { get; init; }
        public ulong Standard { get; init; }
        public ulong Priority { get; init; }
    }
    public static class TallySafeBroadcaster
    {

        private static readonly HttpClient Http = CreateHttpClient();

        private static HttpClient CreateHttpClient()
        {
            var handler = new HttpClientHandler
            {
                AllowAutoRedirect = true,
                AutomaticDecompression = System.Net.DecompressionMethods.All
            };
            var client = new HttpClient(handler)
            {
                Timeout = TimeSpan.FromSeconds(25)
            };
            // Standard desktop browser User-Agent avoids datacenter/VPS 403 blocks on dRPC/PublicNode
            client.DefaultRequestHeaders.UserAgent.ParseAdd(
                "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36");
            return client;
        }

        // =====================================================================
        // 4. ACCOUNT INFO FETCHER (Single-call JSON-RPC batch on the SAME URL)
        // =====================================================================
        public static async Task<(ulong Nonce, decimal BalanceNative, EvmFeeRatesGwei Fees)> FetchEvmAccountAndFeesAsync(
            string coinTag,
            bool isTestnet,
            string address)
        {
            string rpcUrl = GetDefaultEvmRpcUrl(coinTag, isTestnet);
            bool isEtc = coinTag.Equals("etc", StringComparison.OrdinalIgnoreCase);

            var batch = new List<object>
            {
                new { jsonrpc = "2.0", method = "eth_getTransactionCount", @params = new object[] { address, "pending" }, id = 1 },
                new { jsonrpc = "2.0", method = "eth_getBalance", @params = new object[] { address, "latest" }, id = 2 },
                new { jsonrpc = "2.0", method = "eth_gasPrice", @params = Array.Empty<object>(), id = 3 }
            };
            if (!isEtc)
            {
                batch.Add(new { jsonrpc = "2.0", method = "eth_maxPriorityFeePerGas", @params = Array.Empty<object>(), id = 4 });
            }

            string json = JsonSerializer.Serialize(batch);
            using var content = new StringContent(json, Encoding.UTF8);
            content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/json");

            using var resp = await Http.PostAsync(rpcUrl, content);
            string respText = await resp.Content.ReadAsStringAsync();

            if (!resp.IsSuccessStatusCode)
            {
                string preview = respText.Length > 120 ? respText[..120] : respText;
                throw new InvalidOperationException($"HTTP {(int)resp.StatusCode} from {rpcUrl} -> {preview}");
            }

            using var doc = JsonDocument.Parse(respText);
            string nonceHex = "0x0", balHex = "0x0", gasPriceHex = "0x3b9aca00", prioHex = "0x3b9aca00";

            foreach (var item in doc.RootElement.EnumerateArray())
            {
                int id = item.GetProperty("id").GetInt32();
                if (item.TryGetProperty("error", out _)) continue;
                string res = item.GetProperty("result").GetString() ?? "0x0";
                if (id == 1) nonceHex = res;
                else if (id == 2) balHex = res;
                else if (id == 3) gasPriceHex = res;
                else if (id == 4) prioHex = res;
            }

            ulong nonce = Convert.ToUInt64(nonceHex.StartsWith("0x") ? nonceHex[2..] : nonceHex, 16);
            System.Numerics.BigInteger wei = System.Numerics.BigInteger.Parse(
                "0" + (balHex.StartsWith("0x") ? balHex[2..] : balHex),
                System.Globalization.NumberStyles.HexNumber);
            decimal nativeBal = (decimal)wei / 1_000_000_000_000_000_000m;

            ulong gasPriceWei = Convert.ToUInt64(gasPriceHex.StartsWith("0x") ? gasPriceHex[2..] : gasPriceHex, 16);
            ulong prioWei = isEtc ? 0UL : Convert.ToUInt64(prioHex.StartsWith("0x") ? prioHex[2..] : prioHex, 16);

            decimal gasGwei = Math.Max(1m, Math.Round((decimal)gasPriceWei / 1_000_000_000m, 2));
            decimal prioGwei = isEtc ? 0m : Math.Clamp(Math.Round((decimal)prioWei / 1_000_000_000m, 2), 1m, 25m);

            EvmFeeRatesGwei fees;
            if (isEtc)
            {
                fees = new EvmFeeRatesGwei
                {
                    EcoMaxFee = Math.Max(1m, Math.Ceiling(gasGwei)),
                    EcoPrioFee = 0m,
                    StdMaxFee = Math.Max(1m, Math.Ceiling(gasGwei * 1.15m)),
                    StdPrioFee = 0m,
                    PriMaxFee = Math.Max(2m, Math.Ceiling(gasGwei * 1.40m)),
                    PriPrioFee = 0m
                };
            }

            else if (coinTag.Equals("bnb", StringComparison.OrdinalIgnoreCase))
            {
                decimal eco = Math.Max(1m, Math.Ceiling(gasGwei));
                decimal std = Math.Max(1m, Math.Ceiling(gasGwei * 1.15m));
                decimal pri = Math.Max(2m, Math.Ceiling(gasGwei * 1.40m));
                fees = new EvmFeeRatesGwei
                {
                    EcoMaxFee = eco,
                    EcoPrioFee = eco,
                    StdMaxFee = std,
                    StdPrioFee = std,
                    PriMaxFee = pri,
                    PriPrioFee = pri
                };
            }
            else // ETH
            {
                decimal baseApprox = Math.Max(1m, gasGwei - prioGwei);
                decimal ecoP = Math.Max(1m, Math.Floor(prioGwei));
                decimal stdP = Math.Max(1m, Math.Ceiling(prioGwei));
                decimal priP = Math.Max(2m, Math.Ceiling(prioGwei * 1.5m));
                fees = new EvmFeeRatesGwei
                {
                    EcoMaxFee = Math.Ceiling(baseApprox * 1.15m) + ecoP,
                    EcoPrioFee = ecoP,
                    StdMaxFee = Math.Ceiling(baseApprox * 1.35m) + stdP,
                    StdPrioFee = stdP,
                    PriMaxFee = Math.Ceiling(baseApprox * 1.75m) + priP,
                    PriPrioFee = priP
                };
            }

            return (nonce, nativeBal, fees);
        }
        private static string GetUtxoBaseApiUrl(string coinTag, bool isTestnet)
        {
            return (coinTag.ToLowerInvariant(), isTestnet) switch
            {
                ("btc", false) => string.Concat("https://", "mempool.space", "/api"),
                ("btc", true) => string.Concat("https://", "mempool.space", "/testnet4/api"),
                ("ltc", false) => string.Concat("https://", "litecoinspace.org", "/api"),
                ("ltc", true) => string.Concat("https://", "litecoinspace.org", "/testnet/api"),
                _ => throw new ArgumentException($"Unsupported UTXO coin: {coinTag}")
            };
        }
        public static async Task<(List<UtxoItemInfo> AllUtxos, ulong TotalAllSat, UtxoFeeRatesSatPerVB Fees)> FetchUtxosAndFeesAsync(
            string coinTag,
            bool isTestnet,
            string address)
        {
            string baseApi = GetUtxoBaseApiUrl(coinTag, isTestnet);
            string utxoUrl = $"{baseApi}/address/{address}/utxo";
            string feeUrl = $"{baseApi}/v1/fees/recommended";

            using var req = new HttpRequestMessage(HttpMethod.Get, utxoUrl);
            req.Headers.Accept.ParseAdd("application/json");
            using var resp = await Http.SendAsync(req);
            string body = await resp.Content.ReadAsStringAsync();

            if (!resp.IsSuccessStatusCode || !body.TrimStart().StartsWith('['))
            {
                string preview = body.Length > 100 ? body[..100].Replace("\r", "").Replace("\n", " ") : body;
                throw new InvalidOperationException($"HTTP {(int)resp.StatusCode} from {utxoUrl} -> {preview}");
            }

            using var doc = JsonDocument.Parse(body);
            List<UtxoItemInfo> allUtxos = new();
            ulong totalAll = 0;

            foreach (var utxo in doc.RootElement.EnumerateArray())
            {
                string txid = utxo.GetProperty("txid").GetString() ?? "";
                uint vout = utxo.GetProperty("vout").GetUInt32();
                ulong val = utxo.GetProperty("value").GetUInt64();
                bool confirmed = utxo.TryGetProperty("status", out var st) &&
                                 st.TryGetProperty("confirmed", out var confProp) &&
                                 confProp.GetBoolean();

                allUtxos.Add(new UtxoItemInfo { TxId = txid, Vout = vout, ValueSat = val, Confirmed = confirmed });
                totalAll += val;
            }

            allUtxos.Sort((a, b) => b.ValueSat.CompareTo(a.ValueSat));

            UtxoFeeRatesSatPerVB fees = new() { Economy = 1, Standard = 2, Priority = 5 };
            try
            {
                using var feeReq = new HttpRequestMessage(HttpMethod.Get, feeUrl);
                feeReq.Headers.Accept.ParseAdd("application/json");
                using var feeResp = await Http.SendAsync(feeReq);
                if (feeResp.IsSuccessStatusCode)
                {
                    using var fdoc = JsonDocument.Parse(await feeResp.Content.ReadAsStringAsync());
                    var root = fdoc.RootElement;
                    ulong eco = root.TryGetProperty("hourFee", out var h) ? Math.Max(1UL, (ulong)Math.Ceiling(h.GetDouble())) : 1UL;
                    ulong std = root.TryGetProperty("halfHourFee", out var m) ? Math.Max(eco, (ulong)Math.Ceiling(m.GetDouble())) : 2UL;
                    ulong pri = root.TryGetProperty("fastestFee", out var f) ? Math.Max(std, (ulong)Math.Ceiling(f.GetDouble())) : 5UL;
                    fees = new UtxoFeeRatesSatPerVB { Economy = eco, Standard = std, Priority = pri };
                }
            }
            catch { }

            return (allUtxos, totalAll, fees);
        }
        public static async Task<string> FetchGppBalanceAsync(
            string graphFromDomain,
            string walletAddress,
            string tokenSymbolUpper,
            string protocol = "http")
        {
            string url = $"{protocol}://{graphFromDomain.Trim()}/dmz_dw.asmx/ledger_history";
            string form = $"app_name=tallybox&app_version=2.0&in_graph={Uri.EscapeDataString(graphFromDomain.Trim())}&wallet_address={Uri.EscapeDataString(walletAddress)}";
            using var content = new StringContent(form, Encoding.UTF8, "application/x-www-form-urlencoded");
            using var resp = await Http.PostAsync(url, content);
            resp.EnsureSuccessStatusCode();
            string[] parts = (await resp.Content.ReadAsStringAsync()).Split('~');

            for (int i = 6; i < parts.Length - 1; i += 2)
            {
                if (string.Equals(parts[i], tokenSymbolUpper, StringComparison.OrdinalIgnoreCase) &&
                    decimal.TryParse(parts[i + 1], System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out decimal bal))
                {
                    return bal.ToString("0.00000000", System.Globalization.CultureInfo.InvariantCulture);
                }
            }
            return "0.00000000";
        }
        public static (ulong FeeSat, int VBytes, bool HasChangeOutput) CalculateUtxoFee(
            int inputCount,
            ulong totalSelectedInSat,
            ulong sendOutSat,
            ulong rateSatPerVB)
        {
            int nIn = Math.Clamp(inputCount, 1, 3);
            int vBytes2Out = (int)Math.Ceiling(10.5 + (68 * nIn) + (31 * 2));
            ulong fee2Out = (ulong)vBytes2Out * Math.Max(1UL, rateSatPerVB);

            if (totalSelectedInSat >= sendOutSat + fee2Out + 546UL)
            {
                return (fee2Out, vBytes2Out, true);
            }

            int vBytes1Out = (int)Math.Ceiling(10.5 + (68 * nIn) + 31);
            ulong fee1Out = (ulong)vBytes1Out * Math.Max(1UL, rateSatPerVB);
            return (fee1Out, vBytes1Out, false);
        }

        // =====================================================================
        // 1. SINGLE EVM RPC URL (Used for BOTH Account Fetch & Raw Tx Broadcast)
        // =====================================================================
        public static string GetDefaultEvmRpcUrl(string coinTag, bool isTestnet)
        {
            string host = (coinTag.ToLowerInvariant(), isTestnet) switch
            {
                ("eth", false) => string.Join(".", "ethereum-rpc", "publicnode", "com"),
                ("eth", true) => string.Join(".", "ethereum-sepolia-rpc", "publicnode", "com"),
                ("bnb", false) => string.Join(".", "bsc-dataseed", "bnbchain", "org"),
                ("bnb", true) => string.Join(".", "data-seed-prebsc-1-s1", "bnbchain", "org") + ":8545",
                ("etc", false) => string.Join(".", "etc", "etcdesktop", "com"),
                ("etc", true) => string.Join(".", "rpc", "mordor", "etccooperative", "org"),
                _ => throw new ArgumentException($"Unsupported EVM coin tag: {coinTag}")
            };

            return "https://" + host;
        }
        public static async Task<BroadcastResult> BroadcastEvmAsync(
            string coinTag,
            bool isTestnet,
            string signedRawTxHex,
            string? customRpcUrl = null)
        {
            string rpcUrl = string.IsNullOrWhiteSpace(customRpcUrl)
                ? GetDefaultEvmRpcUrl(coinTag, isTestnet)
                : customRpcUrl.Trim();

            string hexPrefixed = signedRawTxHex.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
                ? signedRawTxHex
                : "0x" + signedRawTxHex;

            var rpcBody = new
            {
                jsonrpc = "2.0",
                method = "eth_sendRawTransaction",
                @params = new[] { hexPrefixed },
                id = 1
            };

            string json = JsonSerializer.Serialize(rpcBody);
            using var content = new StringContent(json, Encoding.UTF8);
            content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/json");

            using var resp = await Http.PostAsync(rpcUrl, content);
            string respText = await resp.Content.ReadAsStringAsync();

            if (!resp.IsSuccessStatusCode)
            {
                return new BroadcastResult { Success = false, TxIdOrResponse = $"HTTP {(int)resp.StatusCode}: {respText}", EndpointUsed = rpcUrl };
            }

            using var doc = JsonDocument.Parse(respText);
            if (doc.RootElement.TryGetProperty("error", out var errElem))
            {
                return new BroadcastResult { Success = false, TxIdOrResponse = errElem.ToString(), EndpointUsed = rpcUrl };
            }

            string txHash = doc.RootElement.TryGetProperty("result", out var resElem)
                ? (resElem.GetString() ?? respText)
                : respText;

            return new BroadcastResult { Success = true, TxIdOrResponse = txHash, EndpointUsed = rpcUrl };
        }

        // =====================================================================
        // 2. UTXO BROADCAST (BTC / LTC raw witness tx hex -> text/plain POST)
        // =====================================================================
        public static string GetDefaultUtxoBroadcastUrl(string coinTag, bool isTestnet)
        {
            return (coinTag.ToLowerInvariant(), isTestnet) switch
            {
                ("btc", false) => string.Concat("https://mempool.space", "/api/tx"),
                ("btc", true) => string.Concat("https://mempool.space", "/testnet4/api/tx"),
                ("ltc", false) => string.Concat("https://litecoinspace.org", "/api/tx"),
                ("ltc", true) => string.Concat("https://litecoinspace.org", "/testnet/api/tx"),
                _ => throw new ArgumentException($"Unsupported UTXO coin tag: {coinTag}")
            };
        }
        public static async Task<BroadcastResult> BroadcastUtxoAsync(
            string coinTag,
            bool isTestnet,
            string signedRawTxHex,
            string? customEndpointUrl = null)
        {
            string url = string.IsNullOrWhiteSpace(customEndpointUrl)
                ? GetDefaultUtxoBroadcastUrl(coinTag, isTestnet)
                : customEndpointUrl.Trim();

            using var content = new StringContent(signedRawTxHex.Trim(), Encoding.UTF8, "text/plain");
            using var resp = await Http.PostAsync(url, content);
            string respText = (await resp.Content.ReadAsStringAsync()).Trim();

            return new BroadcastResult
            {
                Success = resp.IsSuccessStatusCode,
                TxIdOrResponse = respText,
                EndpointUsed = url
            };
        }

        // =====================================================================
        // 3. GPP BROADCAST (Matches Python dmz_ods.asmx/order_accept protocol)
        // =====================================================================
        private static readonly Dictionary<string, string> GraphOdsHosts = new(StringComparer.OrdinalIgnoreCase)
        {
            ["gpp_mars.mixoftix.net"] = "gpp_mars_ws.mixoftix.net",
            ["gpp_venus.mixoftix.net"] = "gpp_venus_ws.mixoftix.net",
            ["gpp_pluto.mixoftix.net"] = "gpp_pluto_ws.mixoftix.net"
        };
        public static string ResolveGppOrderAcceptUrl(string graphFromDomain, string protocol = "http", string? customOdsHost = null)
        {
            string host;
            if (!string.IsNullOrWhiteSpace(customOdsHost))
            {
                host = customOdsHost.Trim();
            }
            else if (GraphOdsHosts.TryGetValue(graphFromDomain.Trim(), out var mapped))
            {
                host = mapped;
            }
            else
            {
                // Fallback rule: insert "_ws" before the first dot (e.g., gpp_xyz.mixoftix.net -> gpp_xyz_ws.mixoftix.net)
                int dotIdx = graphFromDomain.IndexOf('.');
                host = dotIdx > 0
                    ? graphFromDomain.Insert(dotIdx, "_ws")
                    : graphFromDomain.Trim();
            }

            return $"{protocol}://{host}/dmz_ods.asmx/order_accept";
        }
        public static async Task<BroadcastResult> BroadcastGppAsync(
            string broadcastOrderCsv,
            string protocol = "http",
            string? customOdsHost = null)
        {
            string[] parts = broadcastOrderCsv.Trim().Split('~');
            if (parts.Length < 22)
                throw new ArgumentException("Invalid GPP BroadcastOrderCsv format (expected 22 tilde-delimited fields).");

            string graphFrom = parts[3];

            // Match Python _perform_broadcast: URL-encode only parts[19] (the_sign) inside order_csv
            parts[19] = Uri.EscapeDataString(parts[19]);
            string quotedOrderCsv = string.Join("~", parts);

            string url = ResolveGppOrderAcceptUrl(graphFrom, protocol, customOdsHost);
            string formBody = $"app_name=tallybox&app_version=2.0&order_csv={quotedOrderCsv}";

            using var content = new StringContent(formBody, Encoding.UTF8, "application/x-www-form-urlencoded");
            using var resp = await Http.PostAsync(url, content);
            string respText = (await resp.Content.ReadAsStringAsync()).Trim();

            bool ok = resp.IsSuccessStatusCode && respText.StartsWith("pending~200~", StringComparison.OrdinalIgnoreCase);

            return new BroadcastResult
            {
                Success = ok,
                TxIdOrResponse = respText,
                EndpointUsed = url
            };
        }

        // =====================================================================
        // 4. SOL BROADCAST 
        // =====================================================================
        public static string GetDefaultSolRpcUrl(bool isTestnet)
        {
            string host = isTestnet
                ? string.Join(".", "api", "devnet", "solana", "com")
                : string.Join(".", "api", "mainnet-beta", "solana", "com");
            return "https://" + host;
        }
        public static async Task<(ulong BalanceLamports, string RecentBlockhash)> FetchSolAccountAndBlockhashAsync(
            bool isTestnet,
            string addressBase58)
        {
            string rpcUrl = GetDefaultSolRpcUrl(isTestnet);
            var batch = new object[]
            {
                new { jsonrpc = "2.0", id = 1, method = "getBalance", @params = new object[] { addressBase58 } },
                new { jsonrpc = "2.0", id = 2, method = "getLatestBlockhash", @params = new object[] { new { commitment = "finalized" } } }
            };

            using var content = new StringContent(JsonSerializer.Serialize(batch), Encoding.UTF8);
            content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/json");

            using var resp = await Http.PostAsync(rpcUrl, content);
            string respText = await resp.Content.ReadAsStringAsync();

            if (!resp.IsSuccessStatusCode)
                throw new InvalidOperationException($"HTTP {(int)resp.StatusCode} from {rpcUrl}: {respText}");

            using var doc = JsonDocument.Parse(respText);
            ulong lamports = 0;
            string blockhash = "";

            foreach (var item in doc.RootElement.EnumerateArray())
            {
                int id = item.GetProperty("id").GetInt32();
                if (item.TryGetProperty("error", out var err))
                    throw new InvalidOperationException($"Solana RPC error: {err}");

                var result = item.GetProperty("result");
                if (id == 1)
                    lamports = result.GetProperty("value").GetUInt64();
                else if (id == 2)
                    blockhash = result.GetProperty("value").GetProperty("blockhash").GetString() ?? "";
            }

            return (lamports, blockhash);
        }
        public static async Task<(bool Exists, ulong RawUnits, string UiAmountString)> FetchSolSplTokenBalanceAsync(
            bool isTestnet,
            string ataAddressBase58)
        {
            string rpcUrl = GetDefaultSolRpcUrl(isTestnet);
            var body = new
            {
                jsonrpc = "2.0",
                id = 1,
                method = "getTokenAccountBalance",
                @params = new object[] { ataAddressBase58.Trim() }
            };

            using var content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8);
            content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/json");

            using var resp = await Http.PostAsync(rpcUrl, content);
            string respText = await resp.Content.ReadAsStringAsync();

            if (!resp.IsSuccessStatusCode)
                throw new InvalidOperationException($"HTTP {(int)resp.StatusCode} from {rpcUrl}: {respText}");

            using var doc = JsonDocument.Parse(respText);
            if (doc.RootElement.TryGetProperty("error", out _))
            {
                // RPC returns error -32602 ("could not find account") when ATA is not initialized on-chain
                return (false, 0UL, "0.000000");
            }

            var val = doc.RootElement.GetProperty("result").GetProperty("value");
            string amountStr = val.GetProperty("amount").GetString() ?? "0";
            string uiStr = val.TryGetProperty("uiAmountString", out var uiProp)
                ? (uiProp.GetString() ?? "0")
                : amountStr;

            return (true, ulong.Parse(amountStr), uiStr);
        }

        public static async Task<decimal> FetchSolUsdPriceAsync()
        {
            try
            {
                string url = "https://binance.com";
                using var resp = await Http.GetAsync(url);
                if (resp.IsSuccessStatusCode)
                {
                    using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
                    string? priceStr = doc.RootElement.GetProperty("price").GetString();
                    if (decimal.TryParse(priceStr, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out decimal p) && p > 0m)
                        return p;
                }
            }
            catch { }

            try
            {
                string url = "https://coingecko.com";
                using var resp = await Http.GetAsync(url);
                if (resp.IsSuccessStatusCode)
                {
                    using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
                    decimal p = doc.RootElement.GetProperty("solana").GetProperty("usd").GetDecimal();
                    if (p > 0m) return p;
                }
            }
            catch { }

            return 150m; // Safe fallback if offline or rate-limited
        }


        public static async Task<BroadcastResult> RequestSolDevnetAirdropAsync(
            string addressBase58,
            ulong lamports = 1_000_000_000UL)
        {
            string rpcUrl = GetDefaultSolRpcUrl(isTestnet: true);
            var body = new
            {
                jsonrpc = "2.0",
                id = 1,
                method = "requestAirdrop",
                @params = new object[] { addressBase58, lamports }
            };

            using var content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8);
            content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/json");

            using var resp = await Http.PostAsync(rpcUrl, content);
            string respText = await resp.Content.ReadAsStringAsync();

            if (!resp.IsSuccessStatusCode)
                return new BroadcastResult { Success = false, TxIdOrResponse = $"HTTP {(int)resp.StatusCode}: {respText}", EndpointUsed = rpcUrl };

            using var doc = JsonDocument.Parse(respText);
            if (doc.RootElement.TryGetProperty("error", out var err))
                return new BroadcastResult { Success = false, TxIdOrResponse = err.ToString(), EndpointUsed = rpcUrl };

            string sig = doc.RootElement.GetProperty("result").GetString() ?? respText;
            return new BroadcastResult { Success = true, TxIdOrResponse = sig, EndpointUsed = rpcUrl };
        }
        public static async Task<BroadcastResult> BroadcastSolAsync(
        bool isTestnet,
        string signedTxBase64)
            {
                string rpcUrl = GetDefaultSolRpcUrl(isTestnet);
                var body = new
                {
                    jsonrpc = "2.0",
                    id = 1,
                    method = "sendTransaction",
                    @params = new object[]
                    {
                        signedTxBase64.Trim(),
                        new { encoding = "base64", preflightCommitment = "confirmed" }
                    }
                };

                using var content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8);
                content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/json");

                using var resp = await Http.PostAsync(rpcUrl, content);
                string respText = await resp.Content.ReadAsStringAsync();

                if (!resp.IsSuccessStatusCode)
                    return new BroadcastResult { Success = false, TxIdOrResponse = $"HTTP {(int)resp.StatusCode}: {respText}", EndpointUsed = rpcUrl };

                using var doc = JsonDocument.Parse(respText);
                if (doc.RootElement.TryGetProperty("error", out var err))
                    return new BroadcastResult { Success = false, TxIdOrResponse = err.ToString(), EndpointUsed = rpcUrl };

                string txSig = doc.RootElement.GetProperty("result").GetString() ?? respText;
                return new BroadcastResult { Success = true, TxIdOrResponse = txSig, EndpointUsed = rpcUrl };
            }


        public static async Task<CoinExchangeQuote> FetchCoinExchangeQuoteAsync(
        string coinTag,
        string source = "Auto",
        Action<string>? onProgress = null)
        {
            string sym = (coinTag ?? "sol").Trim().ToUpperInvariant();
            string src = (source ?? "Auto").Replace("!", "").Trim();

            string[] order = src.Equals("Auto", StringComparison.OrdinalIgnoreCase)
                ? new[] { "MEXC", "Kraken", "CoinPaprika", "CryptoCompare", "KuCoin", "Binance" }
                : new[] { src };

            decimal usdtRate = 0m;
            decimal usdcRate = 0m;
            string usedSource = src;

            if (sym == "USDT")
            {
                onProgress?.Invoke("[EXCHANGE] Deriving USDT/USDC via inverse USDC quote...");
                var usdcQuote = await FetchCoinExchangeQuoteAsync("USDC", source, onProgress);
                decimal invUsdc = (usdcQuote.PriceUsdt > 0m) ? Math.Round(1m / usdcQuote.PriceUsdt, 4) : 1.0000m;
                return new CoinExchangeQuote
                {
                    Symbol = "USDT",
                    Source = usdcQuote.Source,
                    PriceUsdt = 1.0000m,
                    PriceUsdc = invUsdc,
                    UpdatedAt = DateTime.Now
                };
            }


            foreach (string provider in order)
            {
                onProgress?.Invoke($"[EXCHANGE] Querying {provider} for {sym}...");
                try
                {
                    if (provider.Equals("CryptoCompare", StringComparison.OrdinalIgnoreCase))
                    {
                        string host = string.Join(".", "min-api", "cryptocompare", "com");
                        using var resp = await Http.GetAsync("https://" + host + "/data/price?fsym=" + sym + "&tsyms=USDT,USDC");
                        if (resp.IsSuccessStatusCode)
                        {
                            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
                            if (doc.RootElement.TryGetProperty("USDT", out var u) && u.ValueKind == JsonValueKind.Number)
                                usdtRate = u.GetDecimal();
                            if (doc.RootElement.TryGetProperty("USDC", out var c) && c.ValueKind == JsonValueKind.Number)
                                usdcRate = c.GetDecimal();
                        }
                    }
                    else if (provider.Equals("CoinPaprika", StringComparison.OrdinalIgnoreCase))
                    {
                        string? cpId = sym switch
                        {
                            "ETH" => "eth-ethereum",
                            "BNB" => "bnb-binance-coin",
                            "ETC" => "etc-ethereum-classic",
                            "BTC" => "btc-bitcoin",
                            "LTC" => "ltc-litecoin",
                            "SOL" => "sol-solana",
                            "EURC" => "eurc-euro-coin",
                            _ => null
                        };
                        if (cpId != null)
                        {
                            string host = string.Join(".", "api", "coinpaprika", "com");
                            using var resp = await Http.GetAsync("https://" + host + "/v1/tickers/" + cpId);
                            if (resp.IsSuccessStatusCode)
                            {
                                using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
                                decimal usd = Math.Round(doc.RootElement.GetProperty("quotes").GetProperty("USD").GetProperty("price").GetDecimal(), 4);
                                usdtRate = usd;
                                usdcRate = usd;
                            }
                        }
                    }
                    else if (provider.Equals("KuCoin", StringComparison.OrdinalIgnoreCase))
                    {
                        string host = string.Join(".", "api", "kucoin", "com");
                        string baseUrl = "https://" + host + "/api/v1/market/orderbook/level1?symbol=";
                        using var r1 = await Http.GetAsync(baseUrl + sym + "-USDT");
                        if (r1.IsSuccessStatusCode)
                        {
                            using var doc = JsonDocument.Parse(await r1.Content.ReadAsStringAsync());
                            if (doc.RootElement.TryGetProperty("data", out var d) && d.ValueKind == JsonValueKind.Object)
                                decimal.TryParse(d.GetProperty("price").GetString(), System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out usdtRate);
                        }
                        using var r2 = await Http.GetAsync(baseUrl + sym + "-USDC");
                        if (r2.IsSuccessStatusCode)
                        {
                            using var doc = JsonDocument.Parse(await r2.Content.ReadAsStringAsync());
                            if (doc.RootElement.TryGetProperty("data", out var d) && d.ValueKind == JsonValueKind.Object)
                                decimal.TryParse(d.GetProperty("price").GetString(), System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out usdcRate);
                        }
                    }
                    else if (provider.Equals("Binance", StringComparison.OrdinalIgnoreCase))
                    {
                        string host = string.Join(".", "api", "binance", "com");
                        string baseUrl = "https://" + host + "/api/v3/ticker/price?symbol=";
                        using var r1 = await Http.GetAsync(baseUrl + sym + "USDT");
                        if (r1.IsSuccessStatusCode)
                        {
                            using var doc = JsonDocument.Parse(await r1.Content.ReadAsStringAsync());
                            decimal.TryParse(doc.RootElement.GetProperty("price").GetString(), System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out usdtRate);
                        }
                        using var r2 = await Http.GetAsync(baseUrl + sym + "USDC");
                        if (r2.IsSuccessStatusCode)
                        {
                            using var doc = JsonDocument.Parse(await r2.Content.ReadAsStringAsync());
                            decimal.TryParse(doc.RootElement.GetProperty("price").GetString(), System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out usdcRate);
                        }
                    }
                    else if (provider.Equals("MEXC", StringComparison.OrdinalIgnoreCase))
                    {
                        string host = string.Join(".", "api", "mexc", "com");
                        string baseUrl = "https://" + host + "/api/v3/ticker/price?symbol=";
                        using var r1 = await Http.GetAsync(baseUrl + sym + "USDT");
                        if (r1.IsSuccessStatusCode)
                        {
                            using var doc = JsonDocument.Parse(await r1.Content.ReadAsStringAsync());
                            decimal.TryParse(doc.RootElement.GetProperty("price").GetString(), System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out usdtRate);
                        }
                        using var r2 = await Http.GetAsync(baseUrl + sym + "USDC");
                        if (r2.IsSuccessStatusCode)
                        {
                            using var doc = JsonDocument.Parse(await r2.Content.ReadAsStringAsync());
                            decimal.TryParse(doc.RootElement.GetProperty("price").GetString(), System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out usdcRate);
                        }
                    }
                    else if (provider.Equals("Kraken", StringComparison.OrdinalIgnoreCase))
                    {
                        string host = string.Join(".", "api", "kraken", "com");
                        string baseUrl = "https://" + host + "/0/public/Ticker?pair=";
                        using var r1 = await Http.GetAsync(baseUrl + sym + "USDT");
                        if (r1.IsSuccessStatusCode)
                        {
                            using var doc = JsonDocument.Parse(await r1.Content.ReadAsStringAsync());
                            if (doc.RootElement.TryGetProperty("result", out var res) && res.ValueKind == JsonValueKind.Object)
                            {
                                foreach (var prop in res.EnumerateObject())
                                {
                                    if (decimal.TryParse(prop.Value.GetProperty("c")[0].GetString(), System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out decimal p) && p > 0m)
                                        usdtRate = p;
                                }
                            }
                        }
                        string pair = (sym == "EURC") ? "EURCUSD" : (sym + "USDC");
                        using var r2 = await Http.GetAsync(baseUrl + pair);
                        if (r2.IsSuccessStatusCode)
                        {
                            using var doc = JsonDocument.Parse(await r2.Content.ReadAsStringAsync());
                            if (doc.RootElement.TryGetProperty("result", out var res) && res.ValueKind == JsonValueKind.Object)
                            {
                                foreach (var prop in res.EnumerateObject())
                                {
                                    if (decimal.TryParse(prop.Value.GetProperty("c")[0].GetString(), System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out decimal p) && p > 0m)
                                        usdcRate = p;
                                }
                            }
                        }
                    }
                }
                catch { }

                if (usdtRate > 0m || usdcRate > 0m)
                {
                    usedSource = provider;
                    break;
                }
            }

            if (sym == "USDT" && usdtRate <= 0m) usdtRate = 1.0000m;
            if (sym == "USDC" && usdcRate <= 0m) usdcRate = 1.0000m;
            if (usdcRate <= 0m) usdcRate = usdtRate;
            if (usdtRate <= 0m) usdtRate = usdcRate;

            return new CoinExchangeQuote
            {
                Symbol = sym,
                Source = usedSource,
                PriceUsdt = usdtRate,
                PriceUsdc = usdcRate,
                UpdatedAt = DateTime.Now
            };
        }

    }
}

