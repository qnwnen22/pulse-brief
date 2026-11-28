using System.Net;
using System.Text;
using System.Xml.Linq;
using PulseBrief;

namespace PulseBrief.Tests;

public static class RssCategoryRetirementTests
{
    public static async Task RunAsync(Action<bool, string> check)
    {
        const string firstAtKoreaCutoff = "2026-11-22T15:00:00Z";
        const string afterKoreaCutoff = "Mon, 23 Nov 2026 07:00:00 +0900";
        const string beforeKoreaCutoff = "2026-11-22T23:59:59+09:00";
        (string Title, string Description, string? Published, bool Excluded)[] fixtures =
        [
            ("[날씨] 서울 낮 최고 기온 6도", "오늘 날씨는 쌀쌀하다.", firstAtKoreaCutoff, true),
            ("함양군, 관내 버스 무료 운영", "주민 편의를 위한 시내 교통 서비스다.", afterKoreaCutoff, true),
            ("함양군, 내년부터 ‘버스 전면 무료’ 시행", "함양군 관내 대중교통 지원 소식.", afterKoreaCutoff, true),
            ("서울 종로 옥인동에 공영주차장·돌봄시설 조성", "지역 주민의 생활 기반시설을 개선한다.", afterKoreaCutoff, true),
            ("대전, 공영주차장 확대", "지역 주민이 사용할 주차장 시설이다.", afterKoreaCutoff, true),
            ("충북 대체로 맑음…낮 최고 4∼7도", "오늘은 대체로 맑고 춥겠다.", firstAtKoreaCutoff, true),
            ("환절기 비염 관리", "환절기 건강 관리와 알레르기 예방법.", firstAtKoreaCutoff, true),
            ("[날씨] 서울 낮 최고 기온 6도", "날씨 소식입니다.", beforeKoreaCutoff, false),
            ("[날씨] 내일 비 소식", "추운 날씨가 이어진다.", null, false),
            ("[날씨] 내일 비 소식", "추운 날씨가 이어진다.", "invalid date", false),
            ("[날씨] 시간대가 없는 발행 시각", "추운 날씨가 이어진다.", "2026-11-23T07:00:00", false),
            ("전국 보건 정책 개편, 건강보험 예산 조정", "건강 의료 보건 복지.", afterKoreaCutoff, false),
            ("서울, 공영주차장 화재 사고 수사", "지역에서 주차장 시설이 훼손됐다.", firstAtKoreaCutoff, false),
            ("대구, 마을버스 운영 기업 고용 확대", "지역 버스 운행.", firstAtKoreaCutoff, false),
            ("서울, 월드컵 축구 대표팀 응원 행사", "지역 주민센터 앞에서 응원한다.", firstAtKoreaCutoff, false),
            ("서울, 주민센터에서 AI 연구 데이터 발표", "지역 주민 편의 개선.", afterKoreaCutoff, false),
            ("제주의 오후", "제주 지역 소식입니다.", afterKoreaCutoff, false)
        ];
        var rss = new XDocument(new XElement("rss", new XElement("channel",
            new XElement("title", "건강 / 지역"), fixtures.Select((row, index) => new XElement("item",
                new XElement("title", row.Title),
                new XElement("description", row.Description),
                new XElement("link", $"https://example.test/news/{index}"),
                row.Published is null ? null : new XElement("pubDate", row.Published))))));
        XNamespace atom = "http://www.w3.org/2005/Atom";
        var atomFeed = new XDocument(new XElement(atom + "feed",
            new XElement(atom + "entry", new XElement(atom + "title", "[여행] 봄 여행 볼거리"),
                new XElement(atom + "summary", "주말 여행을 가볍게 준비하는 방법."),
                new XElement(atom + "link", new XAttribute("href", "https://example.test/news/atom")),
                new XElement(atom + "published", afterKoreaCutoff)),
            new XElement(atom + "entry", new XElement(atom + "title", "[여행] 최근 수정된 여행 정보"),
                new XElement(atom + "summary", "주말 여행을 가볍게 준비하는 방법."),
                new XElement(atom + "link", new XAttribute("href", "https://example.test/news/atom-updated")),
                new XElement(atom + "updated", afterKoreaCutoff))));
        var feedUrls = new[] { "https://example.test/feed/rss", "https://example.test/feed/atom" };
        using var handler = new FixtureFeedHandler(rss.ToString(), atomFeed.ToString());
        using var http = new HttpClient(handler);
        var collector = new RssCollector(http);
        var selected = await collector.FetchAsync(feedUrls, excludeRetiredCategories: true, CancellationToken.None);
        var selectedIds = selected.Articles.Select(article => article.Url).ToHashSet(StringComparer.Ordinal);
        foreach (var (row, index) in fixtures.Select((row, index) => (row, index)))
            check(selectedIds.Contains($"https://example.test/news/{index}") != row.Excluded,
                $"RSS category retirement did not respect the case: {row.Title} ({row.Published}).");
        check(!selectedIds.Contains("https://example.test/news/atom"), "Atom entries must use the same category boundary.");
        check(selectedIds.Contains("https://example.test/news/atom-updated"), "An Atom update does not establish the original publication date.");
        check(selected.CategoryExcludedCount == fixtures.Count(row => row.Excluded) + 1, "RSS exclusions must be separately counted.");
        check(handler.Requests.SequenceEqual(feedUrls), "Category retirement must preserve RSS requests and must not request article bodies.");
        var baseline = await collector.FetchAsync(feedUrls, excludeRetiredCategories: false, CancellationToken.None);
        check(baseline.CategoryExcludedCount == 0 && baseline.Articles.Count == fixtures.Length + 2,
            "The rollback switch must restore ordinary intake for both RSS and Atom.");
        check(selected.Articles.All(article => article.Id == baseline.Articles.Single(row => row.Url == article.Url).Id)
            && selected.Articles.All(article => article.FeedUrl == (article.Url.EndsWith("/atom-updated", StringComparison.Ordinal) ? feedUrls[1] : feedUrls[0])), "Retained articles changed in identity or source.");
    }

    private sealed class FixtureFeedHandler(string rss, string atom) : HttpMessageHandler
    {
        public List<string> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request.RequestUri!.AbsoluteUri);
            var xml = request.RequestUri.AbsolutePath switch
            {
                "/feed/rss" => rss,
                "/feed/atom" => atom,
                _ => throw new InvalidOperationException("Unexpected article request.")
            };
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(xml, Encoding.UTF8, "application/xml")
            });
        }
    }
}
