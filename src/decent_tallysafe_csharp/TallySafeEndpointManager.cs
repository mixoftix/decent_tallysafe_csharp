using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml.Linq;

namespace decent_tallysafe_csharp
{
    public sealed class GppGraphInfo
    {
        public string Domain { get; init; } = "";
        public string OdsHost { get; init; } = "";
        public string Zone { get; init; } = "";
        public List<string> Tokens { get; init; } = new();
        public string Protocol { get; init; } = "https";

        public override string ToString()
        {
            string tokList = string.Join(",", Tokens);
            return $"{Zone} — {Domain} [{tokList}]";
        }
    }

    public sealed class ExchangeEndpointInfo
    {
        public string Name { get; init; } = "";
        public string UrlTemplate { get; init; } = "";
    }

    public sealed class TallyBoxEndpointManager
    {
        public const string DefaultEndpointsFile = "tallybox_wallet_endpoints.xml";
        private const string UtcFmt = "yyyy-MM-dd HH:mm 'UTC'";

        public string XmlPath { get; }

        public TallyBoxEndpointManager(string xmlPath = DefaultEndpointsFile)
        {
            XmlPath = xmlPath;
            EnsureEndpointsXml();
        }

        private static string NowUtcStr() => DateTime.UtcNow.ToString(UtcFmt, CultureInfo.InvariantCulture);

        public static string ResolveEndpointUrl(string protocol, string domainOrUrl)
        {
            string raw = (domainOrUrl ?? "").Trim();
            if (string.IsNullOrEmpty(raw))
                return "";

            if (raw.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                raw.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                return raw;
            }

            string proto = string.IsNullOrWhiteSpace(protocol)
                ? "https"
                : protocol.Trim().TrimEnd(':', '/');

            return $"{proto}://{raw}";
        }

        public void EnsureEndpointsXml()
        {
            if (File.Exists(XmlPath))
                return;

            string stamp = NowUtcStr();
            XElement mainnetEl = new("mainnet",
                new XElement("utxo",
                    new XAttribute("updated_utc", stamp),
                    new XAttribute("manifest_url", "wallet.mixoftix.net"),
                    new XAttribute("protocol", "https"),
                    new XElement("endpoint", new XAttribute("coin", "btc"), new XAttribute("base_url", string.Join(".", "mempool", "space") + "/api")),
                    new XElement("endpoint", new XAttribute("coin", "ltc"), new XAttribute("base_url", string.Join(".", "litecoinspace", "org") + "/api"))
                ),
                new XElement("evm",
                    new XAttribute("updated_utc", stamp),
                    new XAttribute("manifest_url", "wallet.mixoftix.net"),
                    new XAttribute("protocol", "https"),
                    new XElement("endpoint", new XAttribute("coin", "eth"), new XAttribute("rpc_url", string.Join(".", "ethereum-rpc", "publicnode", "com"))),
                    new XElement("endpoint", new XAttribute("coin", "bnb"), new XAttribute("rpc_url", string.Join(".", "bsc-dataseed", "bnbchain", "org"))),
                    new XElement("endpoint", new XAttribute("coin", "etc"), new XAttribute("rpc_url", string.Join(".", "etc", "etcdesktop", "com")))
                ),
                new XElement("sol",
                    new XAttribute("updated_utc", stamp),
                    new XAttribute("manifest_url", "wallet.mixoftix.net"),
                    new XAttribute("protocol", "https"),
                    new XElement("endpoint", new XAttribute("rpc_url", string.Join(".", "api", "mainnet-beta", "solana", "com")))
                ),
                new XElement("zkl",
                    new XAttribute("updated_utc", stamp),
                    new XAttribute("manifest_url", "wallet.mixoftix.net"),
                    new XAttribute("protocol", "https"),
                    new XElement("endpoint", new XAttribute("coin", "azm"), new XAttribute("rpc_url", ""))
                ),
                new XElement("gpp",
                    new XAttribute("updated_utc", stamp),
                    new XAttribute("manifest_url", "wallet.mixoftix.net"),
                    new XAttribute("protocol", "http"),
                    new XElement("graph", new XAttribute("domain", "gpp_mars.mixoftix.net"), new XAttribute("ods_host", "gpp_mars_ws.mixoftix.net"), new XAttribute("zone", "Mars"), new XAttribute("tokens", "GPP"))
                ),
                new XElement("general",
                    new XAttribute("updated_utc", stamp),
                    new XAttribute("manifest_url", "wallet.mixoftix.net"),
                    new XAttribute("protocol", "https"),
                    new XElement("endpoint", new XAttribute("fetch_url", ""), new XAttribute("broadcast_url", ""))
                )
            );
            XElement testnetEl = new("testnet",
                new XElement("utxo",
                    new XAttribute("updated_utc", stamp),
                    new XAttribute("manifest_url", "wallet.mixoftix.net"),
                    new XAttribute("protocol", "https"),
                    new XElement("endpoint", new XAttribute("coin", "btc"), new XAttribute("base_url", string.Join(".", "mempool", "space") + "/testnet4/api")),
                    new XElement("endpoint", new XAttribute("coin", "ltc"), new XAttribute("base_url", string.Join(".", "litecoinspace", "org") + "/testnet/api"))
                ),
                new XElement("evm",
                    new XAttribute("updated_utc", stamp),
                    new XAttribute("manifest_url", "wallet.mixoftix.net"),
                    new XAttribute("protocol", "https"),
                    new XElement("endpoint", new XAttribute("coin", "eth"), new XAttribute("rpc_url", string.Join(".", "ethereum-sepolia-rpc", "publicnode", "com"))),
                    new XElement("endpoint", new XAttribute("coin", "bnb"), new XAttribute("rpc_url", string.Join(".", "data-seed-prebsc-1-s1", "bnbchain", "org") + ":8545")),
                    new XElement("endpoint", new XAttribute("coin", "etc"), new XAttribute("rpc_url", string.Join(".", "rpc", "mordor", "etccooperative", "org")))
                ),
                new XElement("sol",
                    new XAttribute("updated_utc", stamp),
                    new XAttribute("manifest_url", "wallet.mixoftix.net"),
                    new XAttribute("protocol", "https"),
                    new XElement("endpoint", new XAttribute("rpc_url", string.Join(".", "api", "devnet", "solana", "com")))
                ),
                new XElement("zkl",
                    new XAttribute("updated_utc", stamp),
                    new XAttribute("manifest_url", "wallet.mixoftix.net"),
                    new XAttribute("protocol", "https"),
                    new XElement("endpoint", new XAttribute("coin", "azm"), new XAttribute("rpc_url", ""))
                ),
                new XElement("gpp",
                    new XAttribute("updated_utc", stamp),
                    new XAttribute("manifest_url", "wallet.mixoftix.net"),
                    new XAttribute("protocol", "http"),
                    new XElement("graph", new XAttribute("domain", "gpp_test.mixoftix.net"), new XAttribute("ods_host", "gpp_test_ws.mixoftix.net"), new XAttribute("zone", "Testnet"), new XAttribute("tokens", "GPP,IRR,2ZR"))
                ),
                new XElement("general",
                    new XAttribute("updated_utc", stamp),
                    new XAttribute("manifest_url", "wallet.mixoftix.net"),
                    new XAttribute("protocol", "https"),
                    new XElement("endpoint", new XAttribute("fetch_url", ""), new XAttribute("broadcast_url", ""))
                )
            );

            XElement exchangesEl = new("exchanges",
                new XAttribute("default_source", "Auto"),
                new XAttribute("updated_utc", stamp),
                new XAttribute("manifest_url", "wallet.mixoftix.net"),
                new XAttribute("protocol", "https"),
                new XElement("exchange", new XAttribute("name", "MEXC"), new XAttribute("ticker_url", string.Join(".", "api", "mexc", "com") + "/api/v3/ticker/price?symbol={PAIR}")),
                new XElement("exchange", new XAttribute("name", "Kraken"), new XAttribute("ticker_url", string.Join(".", "api", "kraken", "com") + "/0/public/Ticker?pair={PAIR}")),
                new XElement("exchange", new XAttribute("name", "CoinPaprika"), new XAttribute("ticker_url", string.Join(".", "api", "coinpaprika", "com") + "/v1/tickers/{ID}")),
                new XElement("exchange", new XAttribute("name", "CryptoCompare"), new XAttribute("ticker_url", string.Join(".", "min-api", "cryptocompare", "com") + "/data/price?fsym={SYM}&tsyms=USDT,USDC")),
                new XElement("exchange", new XAttribute("name", "KuCoin"), new XAttribute("ticker_url", string.Join(".", "api", "kucoin", "com") + "/api/v1/market/orderbook/level1?symbol={SYM}-{QUOTE}")),
                new XElement("exchange", new XAttribute("name", "Binance"), new XAttribute("ticker_url", string.Join(".", "api", "binance", "com") + "/api/v3/ticker/price?symbol={PAIR}"))
            );

            XDocument doc = new(
                new XDeclaration("1.0", "utf-8", null),
                new XElement("tallybox_wallet_endpoints",
                    new XAttribute("version", "3.0"),
                    new XAttribute("updated_utc", stamp),
                    new XElement("network_endpoints", mainnetEl, testnetEl, exchangesEl)
                )
            );

            doc.Save(XmlPath);
        }
        private XDocument ReadDocument()
        {
            EnsureEndpointsXml();
            return XDocument.Load(XmlPath);
        }

        private static string NetTag(bool isTestnet) => isTestnet ? "testnet" : "mainnet";

        public string GetFamilyEndpointUrl(bool isTestnet, string family, string coinTag = "")
        {
            XDocument doc = ReadDocument();
            XElement? famEl = doc.Root?
                .Element("network_endpoints")?
                .Element(NetTag(isTestnet))?
                .Element(family.Trim().ToLowerInvariant());

            if (famEl == null)
                return "";

            string proto = (string?)famEl.Attribute("protocol") ?? "https";
            XElement? ep = string.IsNullOrWhiteSpace(coinTag)
                ? famEl.Element("endpoint")
                : famEl.Elements("endpoint")
                    .FirstOrDefault(e => string.Equals((string?)e.Attribute("coin"), coinTag.Trim(), StringComparison.OrdinalIgnoreCase));

            if (ep == null)
                return "";

            string rawHost = (string?)ep.Attribute("base_url") ?? (string?)ep.Attribute("rpc_url") ?? "";
            return ResolveEndpointUrl(proto, rawHost);
        }

        public List<ExchangeEndpointInfo> GetExchangeEndpoints()
        {
            XDocument doc = ReadDocument();
            XElement? exRoot = doc.Root?.Element("network_endpoints")?.Element("exchanges");
            List<ExchangeEndpointInfo> list = new();
            if (exRoot == null)
                return list;

            string proto = (string?)exRoot.Attribute("protocol") ?? "https";
            foreach (XElement ex in exRoot.Elements("exchange"))
            {
                string name = ((string?)ex.Attribute("name") ?? "").Trim();
                string rawU = ((string?)ex.Attribute("ticker_url") ?? "").Trim();
                if (!string.IsNullOrEmpty(name) && !string.IsNullOrEmpty(rawU))
                {
                    list.Add(new ExchangeEndpointInfo
                    {
                        Name = name,
                        UrlTemplate = ResolveEndpointUrl(proto, rawU)
                    });
                }
            }
            return list;
        }

        public List<GppGraphInfo> GetGppGraphs(bool isTestnet, string coinTag = "")
        {
            XDocument doc = ReadDocument();
            XElement? gppEl = doc.Root?
                .Element("network_endpoints")?
                .Element(NetTag(isTestnet))?
                .Element("gpp");

            List<GppGraphInfo> results = new();
            if (gppEl == null)
                return results;

            string proto = (string?)gppEl.Attribute("protocol") ?? "https";
            string wantCoin = (coinTag ?? "").Trim().ToUpperInvariant();

            foreach (XElement g in gppEl.Elements("graph"))
            {
                string dom = ((string?)g.Attribute("domain") ?? "").Trim();
                string ods = ((string?)g.Attribute("ods_host") ?? "").Trim();
                string zone = ((string?)g.Attribute("zone") ?? dom).Trim();
                string toksRaw = ((string?)g.Attribute("tokens") ?? "TLC").Trim().ToUpperInvariant();

                List<string> tokList = toksRaw
                    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .ToList();

                if (!string.IsNullOrEmpty(wantCoin) && !tokList.Contains(wantCoin))
                    continue;

                results.Add(new GppGraphInfo
                {
                    Domain = dom,
                    OdsHost = ods,
                    Zone = zone,
                    Tokens = tokList,
                    Protocol = proto
                });
            }

            return results;
        }

        public (string FetchUrl, string BroadcastUrl) GetGeneralEndpoints(bool isTestnet)
        {
            XDocument doc = ReadDocument();
            XElement? genEl = doc.Root?
                .Element("network_endpoints")?
                .Element(NetTag(isTestnet))?
                .Element("general");

            if (genEl == null)
                return ("", "");

            string proto = (string?)genEl.Attribute("protocol") ?? "https";
            XElement? ep = genEl.Element("endpoint");
            if (ep == null)
                return ("", "");

            string fetchRaw = (string?)ep.Attribute("fetch_url") ?? "";
            string bcastRaw = (string?)ep.Attribute("broadcast_url") ?? "";
            return (ResolveEndpointUrl(proto, fetchRaw), ResolveEndpointUrl(proto, bcastRaw));
        }

    }
}
