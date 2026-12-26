using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Numerics;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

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
        public static TallyBoxEndpointManager Endpoints { get; } = new();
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
            client.DefaultRequestHeaders.UserAgent.ParseAdd("TallySafe-Testbench/3.0");
            return client;
        }

        // =====================================================================
        // 1. FAMILY 1: UTXO (BTC / LTC) — XML-DRIVEN ENDPOINTS
        // =====================================================================
        public static string GetUtxoBaseApiUrl(string coinTag, bool isTestnet)
        {
            string url = Endpoints.GetFamilyEndpointUrl(isTestnet, "utxo", coinTag);
            if (string.IsNullOrWhiteSpace(url))
                throw new InvalidOperationException($"Missing UTXO endpoint for '{coinTag}' in {Endpoints.XmlPath}");
            return url.TrimEnd('/');
        }

        public static async Task<(List<UtxoItemInfo> AllUtxos, ulong TotalAllSat, UtxoFeeRatesSatPerVB Fees)> FetchUtxosAndFeesAsync(
            string coinTag,
            bool isTestnet,
            string address)
        {
            string baseApi = GetUtxoBaseApiUrl(coinTag, isTestnet);
            string utxoUrl = $"{baseApi}/address/{address.Trim()}/utxo";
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

        public static async Task<BroadcastResult> BroadcastUtxoAsync(
            string coinTag,
            bool isTestnet,
            string signedRawTxHex,
            string? customEndpointUrl = null)
        {
            string url = string.IsNullOrWhiteSpace(customEndpointUrl)
                ? $"{GetUtxoBaseApiUrl(coinTag, isTestnet)}/tx"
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
        // 2. FAMILY 2: EVM (ETH / BNB / ETC) — XML-DRIVEN ENDPOINTS
        // =====================================================================
        public static string GetDefaultEvmRpcUrl(string coinTag, bool isTestnet)
        {
            string url = Endpoints.GetFamilyEndpointUrl(isTestnet, "evm", coinTag);
            if (string.IsNullOrWhiteSpace(url))
                throw new InvalidOperationException($"Missing EVM RPC endpoint for '{coinTag}' in {Endpoints.XmlPath}");
            return url;
        }

        public static async Task<(ulong Nonce, decimal BalanceNative, EvmFeeRatesGwei Fees)> FetchEvmAccountAndFeesAsync(
            string coinTag,
            bool isTestnet,
            string address)
        {
            string rpcUrl = GetDefaultEvmRpcUrl(coinTag, isTestnet);
            bool isEtc = coinTag.Equals("etc", StringComparison.OrdinalIgnoreCase);

            var batch = new List<object>
            {
                new { jsonrpc = "2.0", method = "eth_getTransactionCount", @params = new object[] { address.Trim(), "pending" }, id = 1 },
                new { jsonrpc = "2.0", method = "eth_getBalance", @params = new object[] { address.Trim(), "latest" }, id = 2 },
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
            BigInteger wei = BigInteger.Parse(
                "0" + (balHex.StartsWith("0x") ? balHex[2..] : balHex),
                NumberStyles.HexNumber);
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
            else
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
        // 3. FAMILY 3: SOLANA (SOL / SPL) — XML-DRIVEN ENDPOINTS
        // =====================================================================
        public static string GetDefaultSolRpcUrl(bool isTestnet)
        {
            string url = Endpoints.GetFamilyEndpointUrl(isTestnet, "sol");
            if (string.IsNullOrWhiteSpace(url))
                throw new InvalidOperationException($"Missing Solana RPC endpoint in {Endpoints.XmlPath}");
            return url;
        }

        public static async Task<(ulong BalanceLamports, string RecentBlockhash)> FetchSolAccountAndBlockhashAsync(
            bool isTestnet,
            string addressBase58)
        {
            string rpcUrl = GetDefaultSolRpcUrl(isTestnet);
            var batch = new object[]
            {
                new { jsonrpc = "2.0", id = 1, method = "getBalance", @params = new object[] { addressBase58.Trim() } },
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
                return (false, 0UL, "0.000000");
            }

            var val = doc.RootElement.GetProperty("result").GetProperty("value");
            string amountStr = val.GetProperty("amount").GetString() ?? "0";
            string uiStr = val.TryGetProperty("uiAmountString", out var uiProp)
                ? (uiProp.GetString() ?? "0")
                : amountStr;

            return (true, ulong.Parse(amountStr), uiStr);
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
        // =====================================================================
        // 4. FAMILY 5: GPP (TLC / 2ZR) — XML-DRIVEN GRAPH & ODS ENDPOINTS
        // =====================================================================
        public static List<GppGraphInfo> GetAvailableGppGraphs(bool isTestnet, string coinTag = "")
        {
            return Endpoints.GetGppGraphs(isTestnet, coinTag);
        }

        public static string ResolveGppOdsHost(string graphFromDomain, bool isTestnet = false, string? customOdsHost = null)
        {
            if (!string.IsNullOrWhiteSpace(customOdsHost))
                return customOdsHost.Trim();

            string clean = graphFromDomain.Trim();
            foreach (var g in Endpoints.GetGppGraphs(isTestnet))
            {
                if (g.Domain.Equals(clean, StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(g.OdsHost))
                    return g.OdsHost;
            }

            int dotIdx = clean.IndexOf('.');
            return dotIdx > 0 ? clean.Insert(dotIdx, "_ws") : clean;
        }

        public static string ResolveGppOrderAcceptUrl(string graphFromDomain, bool isTestnet = false, string protocol = "https", string? customOdsHost = null)
        {
            string odsHost = ResolveGppOdsHost(graphFromDomain, isTestnet, customOdsHost);
            string baseUrl = TallyBoxEndpointManager.ResolveEndpointUrl(protocol, odsHost).TrimEnd('/');
            return $"{baseUrl}/dmz_ods.asmx/order_accept";
        }

        public static async Task<string> FetchGppBalanceAsync(
            string graphFromDomain,
            string walletAddress,
            string tokenSymbolUpper,
            string protocol = "https")
        {
            string baseUrl = TallyBoxEndpointManager.ResolveEndpointUrl(protocol, graphFromDomain.Trim()).TrimEnd('/');
            string dom = baseUrl.Contains("://") ? baseUrl.Split("://", 2)[1] : baseUrl;
            string url = $"{baseUrl}/dmz_dw.asmx/ledger_history";

            string form = $"app_name=tallybox&app_version=2.0&in_graph={Uri.EscapeDataString(dom)}&wallet_address={Uri.EscapeDataString(walletAddress.Trim())}";
            using var content = new StringContent(form, Encoding.UTF8, "application/x-www-form-urlencoded");
            using var resp = await Http.PostAsync(url, content);
            resp.EnsureSuccessStatusCode();
            string[] parts = (await resp.Content.ReadAsStringAsync()).Split('~');

            for (int i = 6; i < parts.Length - 1; i += 2)
            {
                if (string.Equals(parts[i], tokenSymbolUpper, StringComparison.OrdinalIgnoreCase) &&
                    decimal.TryParse(parts[i + 1], NumberStyles.Any, CultureInfo.InvariantCulture, out decimal bal))
                {
                    return bal.ToString("0.00000000", CultureInfo.InvariantCulture);
                }
            }
            return "0.00000000";
        }

        public static async Task<BroadcastResult> BroadcastGppAsync(
            string broadcastOrderCsv,
            bool isTestnet = false,
            string protocol = "https",
            string? customOdsHost = null)
        {
            string[] parts = broadcastOrderCsv.Trim().Split('~');
            if (parts.Length < 22)
                throw new ArgumentException("Invalid GPP BroadcastOrderCsv format (expected 22 tilde-delimited fields).");

            string graphFrom = parts[3];
            parts[19] = Uri.EscapeDataString(parts[19]);
            string quotedOrderCsv = string.Join("~", parts);

            string url = ResolveGppOrderAcceptUrl(graphFrom, isTestnet, protocol, customOdsHost);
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
        // 5. MULTI-EXCHANGE QUOTE FETCHER — XML-DRIVEN
        // =====================================================================
        public static async Task<CoinExchangeQuote> FetchCoinExchangeQuoteAsync(
            string coinTag,
            string source = "Auto",
            Action<string>? onProgress = null)
        {
            string sym = (coinTag ?? "sol").Trim().ToUpperInvariant();
            string src = (source ?? "Auto").Replace("!", "").Trim();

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

            List<ExchangeEndpointInfo> xmlExchanges = Endpoints.GetExchangeEndpoints();
            var providers = src.Equals("Auto", StringComparison.OrdinalIgnoreCase)
                ? xmlExchanges
                : xmlExchanges.Where(e => e.Name.Equals(src, StringComparison.OrdinalIgnoreCase)).ToList();

            decimal usdtRate = 0m;
            decimal usdcRate = 0m;
            string usedSource = src;

            foreach (var entry in providers)
            {
                string provider = entry.Name;
                string tmpl = entry.UrlTemplate;
                onProgress?.Invoke($"[EXCHANGE] Querying {provider} for {sym}...");
                try
                {
                    if (provider.Equals("CryptoCompare", StringComparison.OrdinalIgnoreCase))
                    {
                        using var resp = await Http.GetAsync(tmpl.Replace("{SYM}", sym));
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
                            using var resp = await Http.GetAsync(tmpl.Replace("{ID}", cpId));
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
                        using var r1 = await Http.GetAsync(tmpl.Replace("{SYM}", sym).Replace("{QUOTE}", "USDT"));
                        if (r1.IsSuccessStatusCode)
                        {
                            using var doc = JsonDocument.Parse(await r1.Content.ReadAsStringAsync());
                            if (doc.RootElement.TryGetProperty("data", out var d) && d.ValueKind == JsonValueKind.Object)
                                decimal.TryParse(d.GetProperty("price").GetString(), NumberStyles.Any, CultureInfo.InvariantCulture, out usdtRate);
                        }
                        using var r2 = await Http.GetAsync(tmpl.Replace("{SYM}", sym).Replace("{QUOTE}", "USDC"));
                        if (r2.IsSuccessStatusCode)
                        {
                            using var doc = JsonDocument.Parse(await r2.Content.ReadAsStringAsync());
                            if (doc.RootElement.TryGetProperty("data", out var d) && d.ValueKind == JsonValueKind.Object)
                                decimal.TryParse(d.GetProperty("price").GetString(), NumberStyles.Any, CultureInfo.InvariantCulture, out usdcRate);
                        }
                    }
                    else if (provider.Equals("Binance", StringComparison.OrdinalIgnoreCase) ||
                             provider.Equals("MEXC", StringComparison.OrdinalIgnoreCase))
                    {
                        using var r1 = await Http.GetAsync(tmpl.Replace("{PAIR}", sym + "USDT"));
                        if (r1.IsSuccessStatusCode)
                        {
                            using var doc = JsonDocument.Parse(await r1.Content.ReadAsStringAsync());
                            decimal.TryParse(doc.RootElement.GetProperty("price").GetString(), NumberStyles.Any, CultureInfo.InvariantCulture, out usdtRate);
                        }
                        using var r2 = await Http.GetAsync(tmpl.Replace("{PAIR}", sym + "USDC"));
                        if (r2.IsSuccessStatusCode)
                        {
                            using var doc = JsonDocument.Parse(await r2.Content.ReadAsStringAsync());
                            decimal.TryParse(doc.RootElement.GetProperty("price").GetString(), NumberStyles.Any, CultureInfo.InvariantCulture, out usdcRate);
                        }
                    }
                    else if (provider.Equals("Kraken", StringComparison.OrdinalIgnoreCase))
                    {
                        using var r1 = await Http.GetAsync(tmpl.Replace("{PAIR}", sym + "USDT"));
                        if (r1.IsSuccessStatusCode)
                        {
                            using var doc = JsonDocument.Parse(await r1.Content.ReadAsStringAsync());
                            if (doc.RootElement.TryGetProperty("result", out var res) && res.ValueKind == JsonValueKind.Object)
                            {
                                foreach (var prop in res.EnumerateObject())
                                {
                                    if (decimal.TryParse(prop.Value.GetProperty("c")[0].GetString(), NumberStyles.Any, CultureInfo.InvariantCulture, out decimal p) && p > 0m)
                                        usdtRate = p;
                                }
                            }
                        }
                        string pair = (sym == "EURC") ? "EURCUSD" : (sym + "USDC");
                        using var r2 = await Http.GetAsync(tmpl.Replace("{PAIR}", pair));
                        if (r2.IsSuccessStatusCode)
                        {
                            using var doc = JsonDocument.Parse(await r2.Content.ReadAsStringAsync());
                            if (doc.RootElement.TryGetProperty("result", out var res) && res.ValueKind == JsonValueKind.Object)
                            {
                                foreach (var prop in res.EnumerateObject())
                                {
                                    if (decimal.TryParse(prop.Value.GetProperty("c")[0].GetString(), NumberStyles.Any, CultureInfo.InvariantCulture, out decimal p) && p > 0m)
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
