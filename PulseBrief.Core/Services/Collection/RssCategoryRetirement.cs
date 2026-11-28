using System.Text.RegularExpressions;

namespace PulseBrief;

/// <summary>기존 분류와 무관하게, RSS 단계에서 중단할 주제가 명확할 때만 새 수집을 거릅니다.</summary>
internal static partial class RssCategoryRetirement
{
    private static readonly DateTimeOffset FirstAffectedPublication =
        KoreaDate.StartOfDay(new DateOnly(2026, 11, 23));

    public static bool ShouldExclude(string title, string summary, DateTimeOffset? publishedAt)
    {
        if (publishedAt is null || publishedAt.Value < FirstAffectedPublication) return false;

        var headline = TextCleaner.Truncate(title, ArticleCategoryClassifier.MetadataTitleLength);
        var description = TextCleaner.Truncate(summary, ArticleCategoryClassifier.MetadataSummaryLength);

        // 출처명이나 지역명만으로 판정하지 않습니다. 충돌하는 기사 중심 주제는 계속 수집합니다.
        if (ProtectedTopic().IsMatch(headline)) return false;
        var metadataCategory = ArticleCategoryClassifier.ForMetadata("", headline, description);
        if (metadataCategory is not ("생활/건강" or "지역" or "사회")) return false;

        if (LifestyleHeadline().IsMatch(headline)) return true;

        return LocalAuthorityHeadline().IsMatch(headline) && LocalService().IsMatch(headline);
    }

    [GeneratedRegex(@"^\s*\[(?:날씨|오늘날씨|내일날씨|기상특보|건강|오늘의 건강|헬스|여행)\]|\[(?:오늘날씨|내일날씨|날씨)\]\s*$|치매\s*(?:예방|의심|검사)|(?:건강|비만|혈압)\s*관리|(?:환절기|겨울철)\s*(?:건강|알레르기|비염|감기)|(?:독감|인플루엔자)\s*(?:예방접종|접종\s*안내)|(?:아침|낮)\s*최고\s*기온|아침\s*최저\s*기온|대체로\s*맑.{0,16}(?:최고\s*(?:기온)?|아침\s*최저)|전국.{0,8}(?:비[·ㆍ/·]눈|눈[·ㆍ/]비).{0,10}예보", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex LifestyleHeadline();

    [GeneratedRegex(@"^\s*(?:\[[^\]\r\n]{1,18}\]\s*)?(?:(?:(?:서울|부산|대구|인천|광주|대전|울산|세종|경기|강원|충북|충남|전북|전남|경북|경남|제주)(?:특별시|광역시|특별자치시|특별자치도|시|도)?|[가-힣]{2,7}(?:시|군|구|시청|군청|구청))\s*(?:[,，:：]|은\s|는\s|이\s|가\s)|(?:서울|부산|대구|인천|광주|대전|울산|세종|경기|강원|충북|충남|전북|전남|경북|경남|제주)\s+(?:[가-힣]{1,7}\s+)?[가-힣]{1,7}(?:읍|면|동|리|구|군)에\s)", RegexOptions.CultureInvariant)]
    private static partial Regex LocalAuthorityHeadline();

    [GeneratedRegex(@"공영\s*주차장|농어촌\s*버스|마을\s*버스|관내\s*버스|(?:시내|급행)\s*버스.{0,12}(?:노선|무료|확대)|버스\s*(?:전면\s*)?무료|돌봄\s*시설|주민\s*(?:편의|센터|설명회)|제설\s*(?:장비|대책)|지역\s*(?:축제|행사)|생활\s*기반\s*시설", RegexOptions.CultureInvariant)]
    private static partial Regex LocalService();

    [GeneratedRegex(@"대통령|국회|정부|정책|위원회|장관|선거|의원|정당|민주당|국민의힘|법안|탄핵|청문회|고용노동부|보건복지부|질병관리청|식약처|예산|금융|금리|기업|산업|증시|투자|수출|매출|물가|고용|보험|주택|사망|부상|화재|사고|수사|경찰|법원|혐의|범죄|파업|집회|소송|복구|재난|올림픽|월드컵|축구|야구|농구|배구|스포츠|\b(?:kbo|lck|ai)\b|인공지능|반도체|바이오|기술|연구|발견|영화|공연|전시|우승|남북|북한|미국|중국|일본|러시아|유럽|중동|트럼프", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ProtectedTopic();
}
