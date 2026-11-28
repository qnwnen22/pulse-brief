namespace PulseBrief;

/// <summary>RSS 수집, 기사 본문 보강, 임베딩, 그룹화를 순서대로 실행하는 뉴스 처리 파이프라인입니다.</summary>
public sealed class NewsPipeline(
    AppPaths paths,
    RssCollector rssCollector,
    IArticleStore store,
    ArticleContentFetcher articleContentFetcher,
    EmbeddingService embeddingService,
    ArticleClusterer clusterer,
    BriefGenerator briefGenerator,
    PipelineRunTracker pipelineRunTracker,
    OperationalLogService operationalLog,
    IConfiguration configuration)
{
    private readonly SemaphoreSlim _lock = new(1, 1);
    private readonly int _processingArticleLimit = Math.Clamp(configuration.GetValue("Pipeline:ProcessingArticleLimit", 5000), 500, 20000);

    private readonly bool _excludeRetiredCategories = configuration.GetValue("Pipeline:ExcludeRetiredCategories", true);

    /// <summary>뉴스 수집 파이프라인을 한 번 실행하고 수집/저장/그룹화 결과를 반환합니다.</summary>
    public async Task<PipelineResult> RunAsync(CancellationToken cancellationToken = default)
    {
        await _lock.WaitAsync(cancellationToken);
        var runId = pipelineRunTracker.MarkStarted();
        await operationalLog.RecordAsync("info", "pipeline_started", "News pipeline started.", cancellationToken: cancellationToken);
        try
        {
            var feeds = await paths.ReadFeedUrlsAsync();
            var (fetched, categoryExcludedCount) = await rssCollector.FetchAsync(feeds, _excludeRetiredCategories, cancellationToken);
            await store.UpsertArticlesAsync(fetched);
            var articles = await store.ReadRecentArticlesAsync(_processingArticleLimit);

            await articleContentFetcher.EnrichMissingContentAsync(articles, cancellationToken);
            await embeddingService.EnsureEmbeddingsAsync(articles);
            await store.SaveArticlesAsync(articles);

            var groups = clusterer.GroupSimilarArticles(articles);
            var enriched = await briefGenerator.EnrichGroupsAsync(groups, articles);
            await store.SaveGroupsAsync(enriched);
            NewsStats? newsStats = null;
            try
            {
                newsStats = await store.RefreshNewsStatsAsync(cancellationToken);
            }
            catch (Exception error) when (error is not OperationCanceledException)
            {
                await operationalLog.RecordAsync("warning", "news_stats_refresh_failed", "News stats refresh failed.", new
                {
                    errorType = error.GetType().Name,
                    error.Message
                }, CancellationToken.None);
            }

            var result = new PipelineResult(fetched.Count + categoryExcludedCount, articles.Count, enriched.Count, DateTimeOffset.UtcNow);
            pipelineRunTracker.MarkCompleted(runId, result);
            await operationalLog.RecordAsync("info", "pipeline_completed", "News pipeline completed.", new
            {
                result.FetchedCount,
                categoryExcludedCount,
                result.ArticleCount,
                result.GroupCount,
                todayArticleCount = newsStats?.TodayArticleCount,
                todayDate = newsStats?.TodayDate,
                result.UpdatedAt
            }, CancellationToken.None);
            return result;
        }
        catch (OperationCanceledException error)
        {
            pipelineRunTracker.MarkFailed(runId, error, "cancelled");
            await operationalLog.RecordAsync("warning", "pipeline_cancelled", "News pipeline was cancelled.", new
            {
                errorType = error.GetType().Name,
                error.Message
            }, CancellationToken.None);
            throw;
        }
        catch (Exception error)
        {
            pipelineRunTracker.MarkFailed(runId, error);
            await operationalLog.RecordAsync("error", "pipeline_failed", "News pipeline failed.", new
            {
                errorType = error.GetType().Name,
                error.Message
            }, CancellationToken.None);
            throw;
        }
        finally
        {
            _lock.Release();
        }
    }
}
