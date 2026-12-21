using Laraue.Apps.LearnLanguage.AppServices.Services.Achievements;
using System.Globalization;
using System.Text;
using Laraue.Apps.LearnLanguage.AppServices.Extensions;
using Laraue.Apps.LearnLanguage.AppServices.Metrics;
using Laraue.Apps.LearnLanguage.AppServices.Repositories;
using Laraue.Apps.LearnLanguage.AppServices.Repositories.Contracts;
using Laraue.Apps.LearnLanguage.AppServices.Resources;
using Laraue.Apps.LearnLanguage.AppServices.Services.LearnModes;
using Laraue.Apps.LearnLanguage.AppServices.Services.Texts;
using Laraue.Apps.LearnLanguage.Contracts.Enums;
using Laraue.Apps.LearnLanguage.DataAccess;
using Laraue.Apps.LearnLanguage.DataAccess.Extensions;
using Laraue.Apps.LearnLanguage.DataAccess.Entities;
using Laraue.Core.DataAccess.EFCore.Extensions;
using Laraue.Core.DateTime.Services.Abstractions;
using Laraue.Telegram.NET.Core.Extensions;
using Laraue.Telegram.NET.Core.Routing;
using Laraue.Telegram.NET.Core.Utils;
using LinqToDB;
using LinqToDB.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Telegram.Bot;
using Telegram.Bot.Types.Enums;
using Telegram.Bot.Types.ReplyMarkups;

namespace Laraue.Apps.LearnLanguage.AppServices.Services.Quiz;

public class QuizService(
    QuizService.IRepository repository,
    ISelectLanguageService selectLanguageService,
    ITelegramBotClient client,
    DatabaseContext context,
    IQuestionsGenerator questionsGenerator,
    IStatsRepository statsRepository,
    LearnLanguageMetrics metrics,
    IAchievementChecker achievementChecker,
    IDateTimeProvider dateTimeProvider,
    ITextsService textsService)
    : IQuizService
{
    
    // TODO - use settings to setup
    // 10 questions with 4 options fit a phone screen and a short break; 20 with 8 were often left unfinished.
    private const int QuestionsCount = 10;
    private const int OptionsCount = 4;

    /// <summary>
    /// The first quiz of a new user is shorter and easy (A1), so it is finished and ends with words in progress.
    /// </summary>
    public const int FirstQuizQuestionsCount = 6;
    private const string FirstQuizCefrLevel = "A1";
    
    /// <summary>
    /// Handle any request related to quiz. If quiz is started handle answers, otherwise handle new quiz window.
    /// </summary>
    public async Task OpenQuizWindowAsync(
        ReplyData replyData,
        QuizRequest request,
        CancellationToken ct = default)
    {
        var hasActiveQuiz = await HasActiveQuizAsync(replyData.UserId, ct);
        
        var task = hasActiveQuiz
            ? OpenNextQuizQuestionWindowAsync(
                replyData,
                previousAnswerResult: null,
                ct)
            : OpenNewQuizWindowAsync(
                replyData,
                request,
                ct);

        await task;
    }

    public async Task ChangeTopicAsync(
        ReplyData replyData,
        ChangeTopicRequest request,
        CancellationToken ct = default)
    {
        var languageId = await ResolveLanguageIdAsync(replyData.UserId, request.LanguageToLearnId, ct);

        await repository.UpdateTopicAsync(
            replyData.UserId,
            languageId,
            request.TopicId,
            request.Enable,
            ct);

        await OpenSelectTopicWindowAsync(
            replyData,
            new SelectTopicRequest { LanguageToLearnId = request.LanguageToLearnId },
            ct);
    }

    public async Task ClearTopicsAsync(
        ReplyData replyData,
        SelectTopicRequest request,
        CancellationToken ct = default)
    {
        var languageId = await ResolveLanguageIdAsync(replyData.UserId, request.LanguageToLearnId, ct);

        await repository.ClearTopicsAsync(replyData.UserId, languageId, ct);

        await OpenSelectTopicWindowAsync(replyData, request, ct);
    }

    public async Task OpenSelectCefrLevelWindowAsync(
        ReplyData replyData,
        SelectCefrLevelRequest request,
        CancellationToken ct = default)
    {
        var languageId = await ResolveLanguageIdAsync(replyData.UserId, request.LanguageToLearnId, ct);
        var topics = await repository.GetUserQuizTopicsAsync(replyData.UserId, languageId, ct);
        var cefrLevels = await repository.GetUserSelectedCefrLevelsAsync(
            replyData.UserId,
            languageId,
            topics.Select(x => x.Id).ToArray(),
            ct);

        var activeCefrLevels = cefrLevels
            .Where(x => x.IsSelected)
            .ToArray();

        var cefrLevelNames = activeCefrLevels.Length > 0
            ? string.Join(" · ", activeCefrLevels.Select(x => x.Name))
            : QuizMode.All;
        
        var tmb = new TelegramMessageBuilder()
            .AppendRow(QuizMode.CefrLevelWithIcon)
            .AppendRow(string.Format(QuizMode.Selected, $"<b>{cefrLevelNames}</b>"));
        
        var buttons = new List<InlineKeyboardButton>();
        
        foreach (var cefrLevel in cefrLevels)
        {
            var buttonTextBuilder = new StringBuilder();
            if (cefrLevel.IsSelected)
                buttonTextBuilder.Append("✅ ");

            buttonTextBuilder.Append($"{cefrLevel.Name} ({cefrLevel.WordsCount})");
            
            var button = new CallbackRoutePath(TelegramRoutes.CefrLevelSelection, RouteMethod.Post)
                .WithQueryParameter(ParameterNames.CefrLevelId, cefrLevel.Id)
                .WithQueryParameter(ParameterNames.Enable, !cefrLevel.IsSelected)
                .WithTranslationDirection(request)
                .ToInlineKeyboardButton(buttonTextBuilder.ToString());
                
            buttons.Add(button);
        }
        
        foreach (var buttonsRow in buttons.Chunk(2))
            tmb.AddInlineKeyboardButtons(buttonsRow);
        
        tmb
            .AddBackMenuButton(new CallbackRoutePath(TelegramRoutes.QuizAdditional)
                .WithTranslationDirection(request))
            .AddMainMenuButton();
        
        await client.EditMessageTextAsync(replyData, tmb, ParseMode.Html, cancellationToken: ct);
    }

    public async Task ChangeCefrLevelAsync(
        ReplyData replyData,
        ChangeCefrLevelRequest request,
        CancellationToken ct = default)
    {
        var languageId = await ResolveLanguageIdAsync(replyData.UserId, request.LanguageToLearnId, ct);

        await repository.UpdateCefrLevelAsync(
            replyData.UserId,
            languageId,
            request.CefrLevelId,
            request.Enable,
            ct);

        await OpenSelectCefrLevelWindowAsync(
            replyData,
            new SelectCefrLevelRequest { LanguageToLearnId = request.LanguageToLearnId },
            ct);
    }

    private string GetTopicNamesString(TopicItemDto[] topicItems)
    {
        var topicNames = QuizMode.All;
        
        if (topicItems.Length > 0)
        {
            const int maxTopicsInTitle = 5;
            var topicsCountMoreThanAllowed = topicItems.Length > maxTopicsInTitle;
            var topicsForMessage = topicItems.Take(maxTopicsInTitle).ToArray();

            var topicNamesBuilder = new StringBuilder();
            topicNamesBuilder.AppendJoin(" · ", topicsForMessage.Select(x => x.Name));
            if (topicsCountMoreThanAllowed)
                topicNamesBuilder
                    .Append(' ')
                    .Append(string.Format(QuizMode.AndMore, topicItems.Length - maxTopicsInTitle));

            topicNames = topicNamesBuilder.ToString();
        }

        return topicNames;
    }

    /// <summary>
    /// The pair the settings belong to: the one in the request, otherwise the saved one, otherwise the pair of the
    /// latest quiz (LAN-58).
    /// </summary>
    private async Task<long> ResolveLanguageIdAsync(Guid userId, long? requestedLanguageId, CancellationToken ct)
    {
        if (requestedLanguageId is not null)
            return requestedLanguageId.Value;

        var saved = await context.Users
            .Where(x => x.Id == userId)
            .Select(x => x.LanguageToLearnId)
            .FirstOrDefaultAsyncEF(ct);
        if (saved is not null)
            return saved.Value;

        return await context.UserQuizzes
            .Where(x => x.UserId == userId)
            .OrderByDescending(x => x.Id)
            .Select(x => x.LanguageId)
            .FirstOrDefaultAsyncEF(ct);
    }

    public async Task OpenSelectTopicWindowAsync(
        ReplyData replyData,
        SelectTopicRequest request,
        CancellationToken ct = default)
    {
        var languageId = await ResolveLanguageIdAsync(replyData.UserId, request.LanguageToLearnId, ct);
        var cefrLevels = await repository
            .GetUserCefrLevelsAsync(replyData.UserId, languageId, ct);
        
        var topics = await repository.GetTopicsAsync(
            replyData.UserId,
            languageId,
            cefrLevels.Select(x => x.Id).ToArray(),
            ct);
        
        var activeTopics = topics
            .Where(t => t.IsSelected)
            .Cast<TopicItemDto>()
            .ToArray();

        var topicNames = GetTopicNamesString(activeTopics);
        
        var tmb = new TelegramMessageBuilder()
            .AppendRow(QuizMode.TopicsWithIcon)
            .AppendRow(string.Format(QuizMode.Selected, $"<b>{topicNames}</b>"));

        if (activeTopics.Length > 0)
        {
            // The words of the whole selection (the topics are alternatives), not of one topic.
            var wordsCount = await repository.GetQuestionsCountByFilterAsync(
                languageId,
                activeTopics.Select(x => x.Id).ToArray(),
                cefrLevels.Select(x => x.Id).ToArray(),
                ct);
            tmb.AppendRow(string.Format(QuizMode.WordsAvailable, wordsCount));
        }

        var buttons = new List<InlineKeyboardButton>();
        foreach (var topic in topics)
        {
            var buttonTextBuilder = new StringBuilder();
            if (topic.IsSelected)
                buttonTextBuilder.Append("✅ ");

            buttonTextBuilder.Append($"{topic.Name} ({topic.WordsCount})");
            
            buttons.Add(new CallbackRoutePath(TelegramRoutes.TopicSelection, RouteMethod.Post)
                .WithQueryParameter(ParameterNames.TopicId, topic.Id)
                .WithQueryParameter(ParameterNames.Enable, !topic.IsSelected)
                .WithTranslationDirection(request)
                .ToInlineKeyboardButton(buttonTextBuilder.ToString()));
        }

        foreach (var buttonsRow in buttons.Chunk(2))
            tmb.AddInlineKeyboardButtons(buttonsRow);

        if (activeTopics.Length > 0)
            tmb.AddInlineKeyboardButtons(
            [
                new CallbackRoutePath(TelegramRoutes.TopicsClear, RouteMethod.Post)
                    .WithTranslationDirection(request)
                    .ToInlineKeyboardButton(QuizMode.ClearAll),
            ]);
        
        tmb
            .AddBackMenuButton(new CallbackRoutePath(TelegramRoutes.QuizAdditional)
                .WithTranslationDirection(request))
            .AddMainMenuButton();
        
        await client.EditMessageTextAsync(replyData, tmb, ParseMode.Html, cancellationToken: ct);
    }

    public async Task OpenQuizAdditionalWindowAsync(
        ReplyData replyData,
        QuizAdditionalRequest request,
        CancellationToken ct = default)
    {
        // The settings are changed before a quiz: an old message can't open them over a quiz in progress.
        if (await HasActiveQuizAsync(replyData.UserId, ct))
        {
            await OpenQuizWindowAsync(
                replyData,
                new QuizRequest { LanguageToLearnId = request.LanguageToLearnId },
                ct);
            return;
        }

        var languageId = await ResolveLanguageIdAsync(replyData.UserId, request.LanguageToLearnId, ct);
        var languageCode = await repository.GetLanguageCodeAsync(languageId, ct);
        var direction = await repository.GetDirectionAsync(replyData.UserId, languageId, ct);
        var showMeanings = await repository.GetShowMeaningsAsync(replyData.UserId, languageId, ct);
        var topics = await repository.GetUserQuizTopicsAsync(replyData.UserId, languageId, ct);
        var cefrLevels = await repository.GetUserCefrLevelsAsync(replyData.UserId, languageId, ct);

        var cefrLevelNames = cefrLevels.Length > 0
            ? string.Join(", ", cefrLevels.Select(x => x.Name))
            : $"{QuizMode.All} (A1-C1)";

        var selectedTranslation = new SelectedTranslation(languageId);
        var tmb = new TelegramMessageBuilder()
            .AppendRow($"<b>{QuizMode.Additional}</b>")
            .AppendRow()
            .AppendRow($"{QuizMode.LanguagePair}: <b>{LanguageNames.Pair(languageCode!, direction)}</b>")
            .AppendRow($"{QuizMode.Topics}: <b>{GetTopicNamesString(topics)}</b>")
            .AppendRow($"{QuizMode.CefrLevel}: <b>{cefrLevelNames}</b>")
            .Append($"{QuizMode.ShowMeanings}: <b>{(showMeanings ? QuizMode.On : QuizMode.Off)}</b>");

        tmb
            .AddInlineKeyboardButtons([
                new CallbackRoutePath(TelegramRoutes.TopicSelection)
                    .WithTranslationDirection(selectedTranslation)
                    .ToInlineKeyboardButton(QuizMode.TopicsWithIcon),
                new CallbackRoutePath(TelegramRoutes.CefrLevelSelection)
                    .WithTranslationDirection(selectedTranslation)
                    .ToInlineKeyboardButton(QuizMode.CefrLevelWithIcon)
            ])
            .AddInlineKeyboardButtons([
                new CallbackRoutePath(TelegramRoutes.QuizMeanings, RouteMethod.Post)
                    .WithQueryParameter(ParameterNames.Enable, !showMeanings)
                    .WithTranslationDirection(selectedTranslation)
                    .ToInlineKeyboardButton(showMeanings ? QuizMode.HideMeaningsButton : QuizMode.ShowMeaningsButton)
            ]);

        tmb
            .AddInlineKeyboardButtons([
                new CallbackRoutePath(TelegramRoutes.QuizLanguagePairs)
                    .WithTranslationDirection(selectedTranslation)
                    .ToInlineKeyboardButton(QuizMode.OtherLanguagePairs)
            ])
            .AddBackMenuButton(new CallbackRoutePath(TelegramRoutes.CurrentQuiz)
                .WithTranslationDirection(selectedTranslation));

        await client.EditMessageTextAsync(replyData, tmb, ParseMode.Html, cancellationToken: ct);
    }

    /// <summary>
    /// One tap to the other pairs the user practises (MIN-68). The pair of the screen stays as it is. They are on the
    /// screen that starts a quiz, where the pair is chosen (LAN-65); the list of all pairs is in the quiz settings.
    /// </summary>
    private async Task AppendOtherPairButtonsAsync(
        TelegramMessageBuilder tmb,
        Guid userId,
        SelectedTranslation selectedTranslation,
        CancellationToken ct)
    {
        var languageId = selectedTranslation.LanguageToLearnId!.Value;
        var otherPracticedPairs = await context.PracticedLanguageIds(userId)
            .Where(id => id != languageId)
            .Join(context.Languages, id => id, l => l.Id, (id, l) => new PracticedPair(l.Id, l.Name))
            .ToArrayAsyncEF(ct);
        var directions = await context.UserLanguageSettings
            .Where(x => x.UserId == userId)
            .ToDictionaryAsyncEF(x => x.LanguageId, x => x.Direction, ct);
        foreach (var pair in LanguageNames.OrderByName(otherPracticedPairs, p => p.LanguageCode))
        {
            tmb.AddInlineKeyboardButtons([
                new CallbackRoutePath(TelegramRoutes.CurrentQuiz)
                    .WithTranslationDirection(new SelectedTranslation(pair.LanguageId))
                    .ToInlineKeyboardButton($"🔁 {LanguageNames.Pair(pair.LanguageCode, directions.GetValueOrDefault(pair.LanguageId))}")
            ]);
        }

    }

    public async Task ChangeDirectionAsync(
        ReplyData replyData,
        ChangeDirectionRequest request,
        CancellationToken ct = default)
    {
        // The direction is chosen before a quiz: an old message can't change one in progress.
        if (!await HasActiveQuizAsync(replyData.UserId, ct))
        {
            var languageId = await ResolveLanguageIdAsync(replyData.UserId, request.LanguageToLearnId, ct);
            await repository.SetDirectionAsync(replyData.UserId, languageId, request.Direction, ct);
        }

        await OpenQuizWindowAsync(
            replyData,
            new QuizRequest { LanguageToLearnId = request.LanguageToLearnId },
            ct);
    }

    public async Task ChangeShowMeaningsAsync(
        ReplyData replyData,
        ChangeShowMeaningsRequest request,
        CancellationToken ct = default)
    {
        // Like the direction, the option is changed before a quiz: an old message can't change one in progress.
        if (!await HasActiveQuizAsync(replyData.UserId, ct))
        {
            var languageId = await ResolveLanguageIdAsync(replyData.UserId, request.LanguageToLearnId, ct);
            await repository.SetShowMeaningsAsync(replyData.UserId, languageId, request.Enable, ct);
        }

        await OpenQuizAdditionalWindowAsync(
            replyData,
            new QuizAdditionalRequest { LanguageToLearnId = request.LanguageToLearnId },
            ct);
    }

    /// <summary>
    /// The start quiz logic.
    /// </summary>
    public async Task StartNewQuizAsync(
        ReplyData replyData,
        StartQuizRequest startQuizRequest,
        CancellationToken ct = default)
    {
        if (!await HasActiveQuizAsync(replyData.UserId, ct))
        {
            var languageId = await ResolveLanguageIdAsync(
                replyData.UserId,
                startQuizRequest.LanguageToLearnId,
                ct);
            var topicData = await repository.GetUserQuizTopicsAsync(replyData.UserId, languageId, ct);
            var cefrLevelData = await repository.GetUserCefrLevelsAsync(replyData.UserId, languageId, ct);

            await CreateQuizAsync(
                replyData.UserId,
                languageId,
                topicData.Select(x => x.Id).ToArray(),
                cefrLevelData.Select(x => x.Id).ToArray(),
                QuestionsCount,
                OptionsCount,
                ct);
        }
        
        await OpenNextQuizQuestionWindowAsync(
            replyData,
            previousAnswerResult: null,
            ct);
    }

    public async Task StartFirstQuizAsync(
        ReplyData replyData,
        long languageToLearnId,
        CancellationToken ct = default)
    {
        if (await context.UserQuizzes.AnyAsync(q => q.UserId == replyData.UserId, ct))
        {
            // Not the first one (e.g. the start message was tapped twice), start a regular quiz.
            await StartNewQuizAsync(
                replyData,
                new StartQuizRequest { LanguageToLearnId = languageToLearnId },
                ct);
            
            return;
        }

        await CreateQuizAsync(
            replyData.UserId,
            languageToLearnId,
            topicIds: [],
            cefrLevelIds: [DefaultContextData.CefrLevels.GetId(FirstQuizCefrLevel)],
            FirstQuizQuestionsCount,
            OptionsCount,
            ct);
        
        await OpenNextQuizQuestionWindowAsync(
            replyData,
            previousAnswerResult: null,
            ct);
    }

    public async Task StartReviewQuizAsync(
        ReplyData replyData,
        StartQuizRequest request,
        CancellationToken ct = default)
    {
        var languageId = request.LanguageToLearnId!.Value;
        var missedWordIds = await HasActiveQuizAsync(replyData.UserId, ct)
            ? []
            : (await statsRepository.GetMostMissedWordsAsync(replyData.UserId, languageId, QuestionsCount, ct))
                .Select(w => w.WordId)
                .ToArray();

        if (missedWordIds.Length == 0)
        {
            // An active quiz is resumed; without missed words it's a regular quiz.
            await StartNewQuizAsync(replyData, request, ct);
            return;
        }

        await using (var transaction = await context.Database.BeginTransactionAsync(ct))
        {
            var quizId = await repository.CreateQuizAsync(replyData.UserId, languageId, ct);
            var questions = await questionsGenerator.GenerateQuestionsForWords(
                languageId,
                missedWordIds,
                OptionsCount,
                ct);
            await repository.SaveQuizQuestionsAsync(quizId, questions, ct);
            await transaction.CommitAsync(ct);
        }

        metrics.RecordQuizStarted();
        await OpenNextQuizQuestionWindowAsync(replyData, previousAnswerResult: null, ct);
    }

    private async Task CreateQuizAsync(
        Guid userId,
        long languageToLearnId,
        long[] topicIds,
        long[] cefrLevelIds,
        int questionsCount,
        int optionsCount,
        CancellationToken ct)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(ct);

        var quizId = await repository.CreateQuizAsync(userId, languageToLearnId, ct);

        var questions = await questionsGenerator.GenerateQuestions(
            userId,
            languageToLearnId,
            topicIds,
            cefrLevelIds,
            questionsCount,
            optionsCount,
            ct);

        await repository.SaveQuizQuestionsAsync(quizId, questions, ct);

        await transaction.CommitAsync(ct);

        metrics.RecordQuizStarted();
    }

    public async Task FinishQuizAsync(ReplyData replyData, CancellationToken ct = default)
    {
        if (!await HasActiveQuizAsync(replyData.UserId, ct))
        {
            // The case when the quiz finished but something went wrong
            await OpenNewQuizWindowAsync(
                replyData,
                new QuizRequest(),
                ct);
            
            return;
        }
        
        await repository.SkipAllQuizQuestions(replyData.UserId, ct);
        await OpenNextQuizQuestionWindowAsync(
            replyData,
            previousAnswerResult: null,
            ct);
    }
    
    public async Task SelectQuizAnswerAsync(
        ReplyData replyData,
        SelectQuizAnswerRequest request,
        CancellationToken ct = default)
    {
        if (!await HasActiveQuizAsync(replyData.UserId, ct))
        {
            return;
        }
        
        var result = await HandleSelectedOptionAsync(
            replyData.UserId,
            request.QuestionId,
            request.SelectedOptionId,
            ct);

        await OpenNextQuizQuestionWindowAsync(
            replyData,
            result,
            ct);
    }

    private Task<bool> HasActiveQuizAsync(Guid userId, CancellationToken ct)
    {
        return repository.HasActiveQuizAsync(userId, ct);
    }

    public async Task OpenLanguagePairsWindowAsync(
        ReplyData replyData,
        QuizRequest request,
        CancellationToken ct = default)
    {
        if (await HasActiveQuizAsync(replyData.UserId, ct))
        {
            await OpenNextQuizQuestionWindowAsync(replyData, previousAnswerResult: null, ct);
            return;
        }

        await selectLanguageService.ShowLanguageWindowAsync(
            QuizMode.ButtonName,
            TelegramRoutes.CurrentQuiz,
            // The list is opened from the quiz settings: back goes there.
            new CallbackRoutePath(TelegramRoutes.QuizAdditional)
                .WithTranslationDirection(new SelectedTranslation(request.LanguageToLearnId)),
            replyData,
            ct);
    }

    /// <summary>
    /// Before start a new quiz ask user to select language pair for this quiz (or take it from settings if set).
    /// </summary>
    private Task OpenNewQuizWindowAsync(
        ReplyData replyData,
        QuizRequest request,
        CancellationToken ct = default)
    {
        return selectLanguageService.ShowLanguageWindowOrHandleRequestAsync(
            request,
            QuizMode.ButtonName,
            TelegramRoutes.CurrentQuiz,
            replyData,
            OpenBeforeQuizStartWindowAsync,
            ct);
    }

    /// <summary>
    /// Draw a window from which the quiz can be launched or options can be changed.
    /// </summary>
    private async Task OpenBeforeQuizStartWindowAsync(
        QuizRequest request,
        ReplyData replyData,
        SelectedTranslation selectedTranslation,
        CancellationToken ct = default)
    {
        var tmb = new TelegramMessageBuilder();
        
        var topics = await repository.GetUserQuizTopicsAsync(
            replyData.UserId,
            selectedTranslation.LanguageToLearnId!.Value,
            ct);
        var topicIds = topics.Select(x => x.Id).ToArray();
        var cefrLevels = await repository.GetUserCefrLevelsAsync(
            replyData.UserId,
            selectedTranslation.LanguageToLearnId!.Value,
            ct);
        var cefrLevelIds = cefrLevels.Select(x => x.Id).ToArray();
        
        var languageCode = await repository.GetLanguageCodeAsync(
            selectedTranslation.LanguageToLearnId!.Value,
            ct);

        var direction = await repository.GetDirectionAsync(
            replyData.UserId,
            selectedTranslation.LanguageToLearnId!.Value,
            ct);

        var dbQuestionsCount = await repository.GetQuestionsCountByFilterAsync(
            selectedTranslation.LanguageToLearnId!.Value,
            topicIds,
            cefrLevelIds,
            ct);

        var learnStat = await repository.GetLearnStatAsync(
            replyData.UserId,
            selectedTranslation.LanguageToLearnId!.Value,
            topicIds,
            cefrLevelIds,
            ct);

        var topicNames = GetTopicNamesString(topics);
        
        var cefrLevelNames = cefrLevels.Length > 0
            ? string.Join(", ", cefrLevels.Select(x => x.Name))
            : $"{QuizMode.All} (A1-C1)";
        
        var questionsToAsk = dbQuestionsCount > QuestionsCount
            ? QuestionsCount
            : dbQuestionsCount;
        
        tmb
            .AppendRow($"<b>{QuizMode.QuizReady}</b>")
            .AppendRow()
            .AppendRow($"{QuizMode.LanguagePair}: <b>{LanguageNames.Pair(languageCode!, direction)}</b>")
            .AppendRow($"{QuizMode.Topics}: <b>{topicNames}</b>")
            .AppendRow($"{QuizMode.CefrLevel}: <b>{cefrLevelNames}</b>")
            .AppendRow($"{QuizMode.QuestionsWillBeAsked}: <b>{questionsToAsk}</b>")
            .AppendRow()
            .AppendRow($"{QuizMode.TotalQuestionsByCriteria}")
            .AppendRow($"{QuizMode.CorrectAnswers}: <b>{learnStat.TotalAnswersCorrect}</b>")
            .AppendRow($"{QuizMode.IncorrectAnswers}: <b>{learnStat.TotalAnswersIncorrect}</b>")
            .AppendRow($"{QuizMode.SkippedAnswers}: <b>{learnStat.TotalAnswersSkipped}</b>")
            .Append($"{QuizMode.Learned}: <b>{learnStat.Learned} / {learnStat.Total}</b> {QuizMode.Meanings}");
            
        tmb
            .AddInlineKeyboardButtons([InlineKeyboardButton.WithCallbackData(
                QuizMode.StartButtonName,
                new CallbackRoutePath(TelegramRoutes.StartQuiz, RouteMethod.Post)
                    .WithTranslationDirection(selectedTranslation))])
            // The direction is chosen here, before the quiz (LAN-59). Topics, CEFR levels and the list of all pairs are
            // on one more screen: the quiz screen keeps to what starts the quiz.
            .AddInlineKeyboardButtons([
                new CallbackRoutePath(TelegramRoutes.QuizDirection, RouteMethod.Post)
                    .WithQueryParameter(ParameterNames.Direction, (int)(direction == LearningDirection.LanguageToEnglish
                        ? LearningDirection.EnglishToLanguage
                        : LearningDirection.LanguageToEnglish))
                    .WithTranslationDirection(selectedTranslation)
                    .ToInlineKeyboardButton(QuizMode.TranslationDirection)
            ]);

        await AppendOtherPairButtonsAsync(tmb, replyData.UserId, selectedTranslation, ct);

        tmb
            .AddInlineKeyboardButtons([
                new CallbackRoutePath(TelegramRoutes.QuizAdditional)
                    .WithTranslationDirection(selectedTranslation)
                    .ToInlineKeyboardButton(QuizMode.Additional)
            ])
            .AddBackMenuButton(TelegramRoutes.Menu);
        
        await client.EditMessageTextAsync(replyData, tmb, ParseMode.Html, cancellationToken: ct);
    }

    private async Task OpenNextQuizQuestionWindowAsync(
        ReplyData replyData,
        HandleSelectedOptionResponse? previousAnswerResult,
        CancellationToken ct = default)
    {
        var tmb = new TelegramMessageBuilder();

        var stats = await repository.GetCurrentQuizStatsAsync(replyData.UserId, ct);
        var direction = await repository.GetDirectionAsync(replyData.UserId, stats.LanguageId, ct);
        var showMeanings = await repository.GetShowMeaningsAsync(replyData.UserId, stats.LanguageId, ct);

        if (previousAnswerResult != null)
        {
            var question = previousAnswerResult.QuestionDto;
            var reverse = direction == LearningDirection.LanguageToEnglish;
            // How the side being learned is read: the English word when English is learned from the user's
            // language, the translation when the user learns that language from English.
            var transcription = reverse ? question.Transcription : question.TranslationTranscription;
            var answerDetails = $"{PartOfSpeechLabel.Get(question.PartOfSpeech)} · {question.CefrLevel}";
            tmb.AppendAnswerFeedback(
                previousAnswerResult.Status,
                reverse ? question.Translation : question.Word,
                reverse ? question.Word : question.Translation,
                // The transcription, part of speech and level are shown after every answer, not only a wrong one.
                string.IsNullOrEmpty(transcription) ? answerDetails : $"[{transcription}] {answerDetails}");
        }

        if (stats.AnsweredQuestions == stats.TotalQuestions)
        {
            await HandleFinishQuizAsync(replyData, stats.Id, stats.LanguageId, ct);
            return;
        }
        
        var data = await repository.GetFlashCardsAsync(stats.Id, stats.LanguageId, direction, ct);

        var details = PartOfSpeechLabel.Get(data.PartOfSpeech);
        if (!string.IsNullOrEmpty(data.CefrLevel))
            details += $" · {data.CefrLevel}";

        // The English definition tells which meaning of the word is asked (LAN-63). It is hidden unless the user
        // turned it on for this pair in the quiz settings (LAN-69).
        if (showMeanings && !string.IsNullOrWhiteSpace(data.Meaning))
        {
            details += $" · {data.Meaning.Trim().Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;")}";
        }

        tmb.AppendQuestion(
            stats.AnsweredQuestions + 1,
            stats.TotalQuestions,
            data.Word,
            details,
            data.FlashCards.Select(x => new QuizMessages.Option(
                x.WordId,
                System.Globalization.CultureInfo.CurrentCulture.TextInfo.ToTitleCase(x.Text))),
            data.QuestionId,
            TelegramRoutes.SelectQuizAnswer,
            TelegramRoutes.FinishQuiz);

        await client.EditMessageTextAsync(replyData, tmb, ParseMode.Html, cancellationToken: ct);
    }

    private async Task HandleFinishQuizAsync(
        ReplyData replyData,
        long quizId,
        long languageId,
        CancellationToken ct = default)
    {
        await repository.SetQuizFinished(quizId, ct);
        metrics.RecordQuizFinished();
        var learnStat = await repository.GetLearnStatAsync(
            replyData.UserId,
            languageId,
            [],
            [],
            ct);
        
        var lastQuizQuestions = await repository.GetLastQuizQuestionsAsync(replyData.UserId, ct);
        var reverse = await repository.GetDirectionAsync(replyData.UserId, languageId, ct)
                      == LearningDirection.LanguageToEnglish;
        var correct = lastQuizQuestions.Where(q => q.Status == UserQuizQuestionStatus.Correct).ToArray();
        var learnedInSessionCount = correct.Count(q => q.LearnedAttempts == QuizAnswer.WinStreakToLearn);
        // A word needs several quizzes to be learned, so show the words that moved towards it as well.
        var inProgressInSessionCount = correct.Count(q => q.LearnedAttempts < QuizAnswer.WinStreakToLearn);

        var tmb = new TelegramMessageBuilder().AppendResults(
            lastQuizQuestions
                .Select(q => reverse
                    ? new QuizMessages.ResultRow(q.Status, q.Translation, q.Word)
                    : new QuizMessages.ResultRow(q.Status, q.Word, q.Translation))
                .ToArray(),
            learnedInSessionCount > 0
                ? $"{QuizMode.Learned}: +{learnedInSessionCount}"
                : null,
            inProgressInSessionCount > 0
                ? string.Format(QuizMode.InProgress, inProgressInSessionCount)
                : null);

        tmb
            .AppendRow(CommonStrings.Divider)
            .AppendRow(QuizMode.OverallProgress)
            .AppendRow($"{QuizMode.CorrectAnswers}: {learnStat.TotalAnswersCorrect}")
            .AppendRow($"{QuizMode.IncorrectAnswers}: {learnStat.TotalAnswersIncorrect}")
            .AppendRow($"{QuizMode.SkippedAnswers}: {learnStat.TotalAnswersSkipped}");

        if (learnStat.Learned > 0)
            tmb.Append($"{QuizMode.Learned}: {learnStat.Learned} / {learnStat.Total} {QuizMode.Meanings}");
            
        // After the first finished quiz the daily reminder is turned on for the user (MIN-81): nothing to ask,
        // the first reminder carries the button to turn it off. Not for a user who already has it.
        var isFirstFinishedQuiz = await context.UserQuizzes
            .CountAsync(q => q.UserId == replyData.UserId && q.Status == UserQuizStatus.Finished, ct) == 1;
        if (isFirstFinishedQuiz)
        {
            var reminderTime = TimeOnly.FromDateTime(dateTimeProvider.UtcNow);
            var turnedOn = await context.Users
                .Where(u => u.Id == replyData.UserId && u.ReminderTime == null)
                .ExecuteUpdateAsync(u => u.SetProperty(x => x.ReminderTime, reminderTime), ct);
            if (turnedOn > 0)
            {
                tmb
                    .AppendRow()
                    .AppendRow(string.Format(Menu.ReminderOnByDefault, reminderTime.ToString("HH:mm")));
            }
        }

        // The words of the second quiz are enough for an AI text from them: tell about it (LAN-55).
        var announceTexts = await textsService.ShouldAnnounceAsync(replyData.UserId, ct);
        if (announceTexts)
            tmb.AppendRow().AppendRow(AiTexts.Announce);

        tmb.AddInlineKeyboardButtons([
            InlineKeyboardButton.WithCallbackData(
                Buttons.RepeatQuiz,
                new CallbackRoutePath(TelegramRoutes.StartQuiz, RouteMethod.Post)
                    .WithTranslationDirection(new SelectedTranslation(languageId)))
        ]);

        // To change the settings (or the pair) before the next quiz: the screen that starts a quiz has them.
        tmb.AddInlineKeyboardButtons([
            new CallbackRoutePath(TelegramRoutes.CurrentQuiz)
                .WithTranslationDirection(new SelectedTranslation(languageId))
                .ToInlineKeyboardButton(Buttons.ChangeQuiz)
        ]);

        if (announceTexts)
            tmb.AddInlineKeyboardButtons([InlineKeyboardButton.WithCallbackData(AiTexts.Button, TelegramRoutes.Texts)]);

        tmb.AddMainMenuButton();
        
        await client.EditMessageTextAsync(replyData, tmb, ParseMode.Html, cancellationToken: ct);

        // Achievements are checked by a background job, which sends a message about new ones.
        await achievementChecker.RequestCheckAsync(replyData.UserId, ct);
    }

    /// <returns>True if request handled and processing should be stopped.</returns>
    private async Task<HandleSelectedOptionResponse?> HandleSelectedOptionAsync(
        Guid userId,
        long questionId,
        long selectedOptionId,
        CancellationToken ct = default)
    {
        var currentQuestion = await repository.GetQuestion(userId, ct);
        if (currentQuestion.QuestionId != questionId)
            // Race condition, the answer is already processed
            return null;

        var status = QuizAnswer.GetStatus(selectedOptionId, currentQuestion.CorrectWordId);
        
        await repository.SetQuizQuestionStatus(currentQuestion.QuestionId, status, ct);
        metrics.RecordQuizAnswer(status);

        var increaseWinStreak = status == UserQuizQuestionStatus.Correct;
        await repository.UpdateTranslationWinStreakAsync(
            currentQuestion.CorrectWordId,
            currentQuestion.LanguageId,
            userId,
            increaseWinStreak,
            ct);

        return new HandleSelectedOptionResponse
        {
            Status = status,
            QuestionDto = currentQuestion
        };
    }

    public class HandleSelectedOptionResponse
    {
        public required UserQuizQuestionStatus Status { get; set; }
        public required QuestionDto QuestionDto { get; set; }
    }

    public interface IRepository
    {
        Task<bool> HasActiveQuizAsync(Guid userId, CancellationToken ct = default);
        
        Task<long> CreateQuizAsync(
            Guid userId,
            long languageId,
            CancellationToken ct = default);
        
        Task SetQuizFinished(long quizId, CancellationToken ct = default);
        Task SaveQuizQuestionsAsync(long quizId, NewQuestionDto[] questions, CancellationToken ct = default);
        Task SkipAllQuizQuestions(Guid userId, CancellationToken ct = default);
        Task<FlashCardsDto> GetFlashCardsAsync(
            long quizId,
            long languageId,
            LearningDirection direction,
            CancellationToken ct = default);
        Task<LearningDirection> GetDirectionAsync(Guid userId, long languageId, CancellationToken ct = default);
        Task SetDirectionAsync(
            Guid userId,
            long languageId,
            LearningDirection direction,
            CancellationToken ct = default);
        Task<bool> GetShowMeaningsAsync(Guid userId, long languageId, CancellationToken ct = default);
        Task SetShowMeaningsAsync(Guid userId, long languageId, bool show, CancellationToken ct = default);
        Task<QuestionDto> GetQuestion(Guid userId, CancellationToken ct = default);
        Task SetQuizQuestionStatus(long questionId, UserQuizQuestionStatus status, CancellationToken ct = default);
        Task UpdateTranslationWinStreakAsync(long wordId, long languageId, Guid userId, bool increase, CancellationToken ct = default);
        Task<CurrentQuizStats> GetCurrentQuizStatsAsync(Guid userId, CancellationToken ct = default);
        Task<LastQuizStatsQuestion[]> GetLastQuizQuestionsAsync(Guid userId, CancellationToken ct = default);
        
        Task<LearnStat> GetLearnStatAsync(
            Guid userId,
            long languageId,
            long[] topicIds,
            long[] cefrLevelIds,
            CancellationToken ct = default);
        
        Task<string?> GetLanguageCodeAsync(long languageId, CancellationToken ct = default);
        Task<TopicItemDto[]> GetUserQuizTopicsAsync(
            Guid userId,
            long languageId,
            CancellationToken ct = default);
        
        Task<CefrLevelItemDto[]> GetUserCefrLevelsAsync(
            Guid userId,
            long languageId,
            CancellationToken ct = default);
        
        Task<int> GetQuestionsCountByFilterAsync(
            long languageId,
            long[] topicIds,
            long[] cefrLevelIds,
            CancellationToken ct = default);
        
        Task<UserTopicItemDto[]> GetTopicsAsync(
            Guid userId,
            long languageId,
            long[] cefrLevelIds,
            CancellationToken ct = default);
        
        Task<UserCefrLevelItemDto[]> GetUserSelectedCefrLevelsAsync(
            Guid userId,
            long languageId,
            long[] topicIds,
            CancellationToken ct = default);
        
        Task ClearTopicsAsync(
            Guid userId,
            long languageId,
            CancellationToken ct = default);
        
        Task UpdateTopicAsync(
            Guid userId,
            long languageId,
            long topicId,
            bool enable,
            CancellationToken ct = default);
        
        Task UpdateCefrLevelAsync(
            Guid userId,
            long languageId,
            long cefrLevelId,
            bool enable,
            CancellationToken ct = default);
    }

    public class FlashCard
    {
        public required long WordId { get; set; }
        public required string Text { get; set; }
    }

    public class CurrentQuizStats
    {
        public long Id { get; set; }
        public long LanguageId { get; set; }
        public int TotalQuestions { get; set; }
        public int AnsweredQuestions { get; set; }
    }

    public class LastQuizStatsQuestion
    {
        public required string Word { get; init; }
        public required string Translation { get; init; }
        public required string? Transcription { get; init; }
        public required UserQuizQuestionStatus Status { get; init; }
        public required int LearnedAttempts { get; init; }
    }
    
    public class LearnStat
    {
        public required int Learned { get; init; }
        public required int Total { get; init; }
        public required int TotalAnswersSkipped { get; init; }
        public required int TotalAnswersCorrect { get; init; }
        public required int TotalAnswersIncorrect { get; init; }
    }
    
    public class FlashCardsDto
    {
        public required string Word { get; set; }
        public required string PartOfSpeech { get; set; }
        public required string? CefrLevel { get; set; }
        public required string? Meaning { get; set; }
        public required FlashCard[] FlashCards { get; set; }
        public required long QuestionId { get; set; }
    }

    public class QuestionDto
    {
        public long CorrectWordId { get; init; }
        public long QuestionId { get; init; }
        public required string Word { get; init; }
        public required string Translation { get; init; }
        public required string? Transcription { get; init; }
        public required string? TranslationTranscription { get; init; }
        public required long LanguageId { get; init; }
        public required string PartOfSpeech { get; init; }
        public required string CefrLevel { get; init; }
    }

    public class TopicItemDto
    {
        public long Id { get; init; }
        public int WordsCount { get; init; }
        public required string Name { get; init; }
    }
    
    public class UserTopicItemDto : TopicItemDto
    {
        public required bool IsSelected { get; init; }
        public required bool IsEnabled { get; init; }
        public required int Order { get; init; }
    }

    public class CefrLevelItemDto
    {
        public long Id { get; init; }
        public int WordsCount { get; init; }
        public required string Name { get; init; }
    }

    public class UserCefrLevelItemDto : CefrLevelItemDto
    {
        public required bool IsSelected { get; init; }
    }
    
    public class Repository(DatabaseContext context, IDateTimeProvider dateTimeProvider) : IRepository
    {
        public Task<bool> HasActiveQuizAsync(Guid userId, CancellationToken ct = default)
        {
            return context.UserQuizzes
                .Where(x => x.UserId == userId)
                .Where(x => x.Status == UserQuizStatus.Active)
                .AnyAsyncLinqToDB(ct);
        }

        public async Task<long> CreateQuizAsync(
            Guid userId,
            long languageId,
            CancellationToken ct = default)
        {
            var quiz = new UserQuiz
            {
                UserId = userId,
                Status = UserQuizStatus.Active,
                CreatedAt = dateTimeProvider.UtcNow,
                LanguageId = languageId,
            };
            
            context.Add(quiz);
            
            await context.SaveChangesAsync(ct);

            // The pair a quiz is started in is the main one from now on: the next time the quiz opens at once,
            // without the language picker (LAN-64).
            await context.Users
                .Where(x => x.Id == userId)
                .ExecuteUpdateAsync(update => update.SetProperty(x => x.LanguageToLearnId, languageId), ct);
            
            return quiz.Id;
        }

        public Task SetQuizFinished(long quizId, CancellationToken ct = default)
        {
            return context.UserQuizzes
                .Where(q => q.Id == quizId)
                .ExecuteUpdateAsync(update => update
                        .SetProperty(x => x.Status, UserQuizStatus.Finished)
                        .SetProperty(x => x.FinishedAt, dateTimeProvider.UtcNow),
                    ct);
        }

        public async Task SaveQuizQuestionsAsync(
            long quizId,
            NewQuestionDto[] questions,
            CancellationToken ct = default)
        {
            foreach (var question in questions)
            {
                var entity = new UserQuizQuestion
                {
                    WordId = question.WordId,
                    Status = UserQuizQuestionStatus.New,
                    QuizId = quizId,
                    OptionIds = question.OptionIds,
                };
                
                context.UserQuizQuestions.Add(entity);
            }

            await context.SaveChangesAsync(ct);
        }

        public Task SkipAllQuizQuestions(Guid userId, CancellationToken ct = default)
        {
            return context.UserQuizQuestions
                .Where(x => x.Quiz.UserId == userId)
                .Where(x => x.Quiz.Status == UserQuizStatus.Active)
                .Where(x => x.Status == UserQuizQuestionStatus.New)
                .UpdateAsync(question => new UserQuizQuestion
                {
                    Status = UserQuizQuestionStatus.Skipped,
                    AnsweredAt = dateTimeProvider.UtcNow,
                }, ct);
        }

        public async Task<FlashCardsDto> GetFlashCardsAsync(
            long quizId,
            long languageId,
            LearningDirection direction,
            CancellationToken ct = default)
        {
            var nextQuizQuestion = await context.UserQuizQuestions
                .Where(x => x.QuizId == quizId)
                .Where(x => x.Status == UserQuizQuestionStatus.New)
                .OrderBy(x => x.Id)
                .Select(x => new
                {
                    x.Id,
                    x.OptionIds,
                    x.Word.Text,
                    Translation = context.Translations
                        .Where(y => y.LanguageId == languageId)
                        .First(y => y.WordId == x.WordId)
                        .Text,
                    PartOfSpeech = x.Word.PartOfSpeech!.Name,
                    CefrLevel = x.Word.CefrLevel!.Name,
                    x.Word.Meaning,
                })
                .FirstOrThrowNotFoundEFAsync($"Active quiz: {quizId} is not found", ct);

            // The same words are the options in both directions: only the side shown differs (LAN-59).
            var flashCards = direction == LearningDirection.LanguageToEnglish
                ? await context.Words
                    .Where(x => nextQuizQuestion.OptionIds.Contains(x.Id))
                    .Select(x => new FlashCard
                    {
                        WordId = x.Id,
                        Text = x.Text,
                    })
                    .OrderBy(x => x.Text)
                    .ToArrayAsyncEF(ct)
                : await context.Translations
                    .Where(x => x.LanguageId == languageId)
                    .Where(x => nextQuizQuestion.OptionIds.Contains(x.WordId))
                    .Select(x => new FlashCard
                    {
                        WordId = x.WordId,
                        Text = x.Text,
                    })
                    .OrderBy(x => x.Text)
                    .ToArrayAsyncEF(ct);

            return new FlashCardsDto
            {
                Word = direction == LearningDirection.LanguageToEnglish
                    ? nextQuizQuestion.Translation
                    : nextQuizQuestion.Text,
                FlashCards = flashCards,
                PartOfSpeech = nextQuizQuestion.PartOfSpeech,
                CefrLevel = nextQuizQuestion.CefrLevel,
                Meaning = nextQuizQuestion.Meaning,
                QuestionId = nextQuizQuestion.Id,
            };
        }

        public Task<QuestionDto> GetQuestion(Guid userId, CancellationToken ct = default)
        {
            return context.UserQuizQuestions
                .Where(x => x.Quiz.UserId == userId)
                .Where(x => x.Quiz.Status == UserQuizStatus.Active)
                .Where(x => x.Status == UserQuizQuestionStatus.New)
                .OrderBy(x => x.Id)
                .Select(x => new QuestionDto
                {
                    Word = x.Word.Text,
                    CorrectWordId = x.WordId,
                    QuestionId = x.Id,
                    LanguageId = x.Quiz.LanguageId,
                    Translation = context.Translations
                        .Where(y => y.LanguageId == x.Quiz.LanguageId)
                        .First(y => y.WordId == x.WordId)
                        .Text,
                    Transcription = x.Word.Transcription,
                    TranslationTranscription = context.Translations
                        .Where(y => y.LanguageId == x.Quiz.LanguageId)
                        .First(y => y.WordId == x.WordId)
                        .Transcription,
                    PartOfSpeech = x.Word.PartOfSpeech!.Name,
                    CefrLevel = x.Word.CefrLevel!.Name,
                })
                .FirstOrThrowNotFoundEFAsync("Active question is not found", ct);
        }

        public Task SetQuizQuestionStatus(long questionId, UserQuizQuestionStatus status, CancellationToken ct = default)
        {
            return context.UserQuizQuestions
                .Where(x => x.Id == questionId)
                .ExecuteUpdateAsync(x => x
                    .SetProperty(y => y.Status, status)
                    .SetProperty(y => y.AnsweredAt, dateTimeProvider.UtcNow),
                     ct);
        }

        public Task UpdateTranslationWinStreakAsync(long wordId, long languageId,  Guid userId, bool increase, CancellationToken ct = default)
        {
            return context.LearnedTranslations
                .Merge()
                .Using([new LearnedTranslation { WordId = wordId, LanguageId = languageId, UserId = userId}])
                .On(
                    x => new { x.WordId, x.LanguageId, x.UserId },
                    x => new { x.WordId, x.LanguageId, x.UserId })
                .InsertWhenNotMatched(x => new LearnedTranslation
                {
                    LanguageId = x.LanguageId,
                    WordId = x.WordId,
                    UserId = x.UserId,
                    WinStreakCount = increase ? 1 : 0,
                    LearnedAt =  increase ? x.WinStreakCount + 1 >= QuizAnswer.WinStreakToLearn ? dateTimeProvider.UtcNow : null : null,
                })
                .UpdateWhenMatched((o, n) => new LearnedTranslation
                {
                    WinStreakCount = increase ? o.WinStreakCount + 1 : 0,
                    LearnedAt = increase ? o.WinStreakCount + 1 >= QuizAnswer.WinStreakToLearn ? dateTimeProvider.UtcNow : null : null,
                })
                .MergeAsync(ct);
        }

        public Task<CurrentQuizStats> GetCurrentQuizStatsAsync(Guid userId, CancellationToken ct = default)
        {
            return context.UserQuizzes
                .Where(q => q.UserId == userId)
                .Where(q => q.Status == UserQuizStatus.Active)
                .Select(x => new CurrentQuizStats
                {
                    TotalQuestions = x.UserQuizQuestions.Count,
                    AnsweredQuestions = x.UserQuizQuestions.Count(y => y.Status != UserQuizQuestionStatus.New),
                    Id = x.Id,
                    LanguageId = x.LanguageId,
                })
                .FirstOrThrowNotFoundEFAsync("Active quiz is not found", ct);
        }

        public async Task<LastQuizStatsQuestion[]> GetLastQuizQuestionsAsync(Guid userId, CancellationToken ct = default)
        {
            var quiz = await context.UserQuizzes
                .Where(q => q.UserId == userId)
                .Where(q => q.Status != UserQuizStatus.Active)
                .OrderByDescending(x => x.FinishedAt)
                .Select(x => new { x.Id })
                .FirstOrDefaultAsyncEF(ct);

            if (quiz == null)
            {
                return [];
            }
            
            return await context.UserQuizQuestions
                .Where(x => x.QuizId == quiz.Id)
                .OrderBy(x => x.Id)
                .Select(x => new LastQuizStatsQuestion
                {
                    Status = x.Status,
                    Word = x.Word.Text,
                    Translation = context.Translations
                        .Where(y => y.LanguageId == x.Quiz.LanguageId)
                        .First(y => y.WordId == x.WordId)
                        .Text,
                    Transcription = x.Word.Transcription,
                    LearnedAttempts = context.LearnedTranslations
                        .Where(t => t.LanguageId == x.Quiz.LanguageId)
                        .Where(t => t.UserId == x.Quiz.UserId)
                        .Where(t => t.WordId == x.WordId)
                        .Select(t => t.WinStreakCount)
                        .FirstOrDefault()
                })
                .ToArrayAsyncEF(ct);
        }

        public async Task<LearnStat> GetLearnStatAsync(
            Guid userId,
            long languageId,
            long[] topicIds,
            long[] cefrLevelIds,
            CancellationToken ct = default)
        {
            var query = context.LearnedTranslations
                .Where(q => q.UserId == userId)
                .Where(q => q.LanguageId == languageId);
            
            if (topicIds.Length > 0)
                query = query.Where(tr => tr.Word.Topics
                    .Any(t => topicIds.Any(topicId => t.TopicId == topicId)));
            
            if (cefrLevelIds.Length > 0)
                query = query
                    .Where(tr => cefrLevelIds
                        .Any(cefrLevelId => tr.Word.CefrLevelId == cefrLevelId));
            
            var learnedCount = await query
                .CountAsyncEF(x => x.LearnedAt != null, ct);
            
            var totalCountQuery = context.Translations
                .Where(x => x.LanguageId == languageId);
            
            if (topicIds.Length > 0)
                totalCountQuery = totalCountQuery
                    .Where(tr => tr.Word.Topics
                        .Any(t => topicIds.Any(topicId => t.TopicId == topicId)));
            
            if (cefrLevelIds.Length > 0)
                totalCountQuery = totalCountQuery
                    .Where(tr => cefrLevelIds
                        .Any(cefrLevelId => tr.Word.CefrLevelId == cefrLevelId));

            var answersStatQuery = context.UserQuizQuestions
                .Where(q => q.Quiz.UserId == userId)
                .Where(q => q.Quiz.LanguageId == languageId)
                .Where(q => q.Status != UserQuizQuestionStatus.New);
            
            if (topicIds.Length > 0)
                answersStatQuery = answersStatQuery
                    .Where(q => q.Word.Topics
                        .Any(t => topicIds.Any(topicId => t.TopicId == topicId)));
            
            if (cefrLevelIds.Length > 0)
                answersStatQuery = answersStatQuery
                    .Where(q => cefrLevelIds
                        .Any(cefrLevelId => q.Word.CefrLevelId == cefrLevelId));

            var answersStat = await answersStatQuery
                .GroupBy(q => q.Status)
                .Select(q => new
                {
                    q.Key,
                    Count = q.Count(),
                })
                .ToDictionaryAsyncEF(x => x.Key, x => x.Count, ct);
            
            var totalCount = await totalCountQuery.CountAsyncEF(ct);

            return new LearnStat
            {
                Learned = learnedCount,
                Total = totalCount,
                TotalAnswersCorrect = answersStat
                    .GetValueOrDefault(UserQuizQuestionStatus.Correct),
                TotalAnswersIncorrect = answersStat
                    .GetValueOrDefault(UserQuizQuestionStatus.Incorrect),
                TotalAnswersSkipped = answersStat
                    .GetValueOrDefault(UserQuizQuestionStatus.Skipped),
            };
        }

        public Task<string?> GetLanguageCodeAsync(long languageId, CancellationToken ct = default)
        {
            return context.Languages
                .Where(x => x.Id == languageId)
                .Select(x => x.Name)
                .FirstOrDefaultAsyncEF(ct);
        }

        public Task<TopicItemDto[]> GetUserQuizTopicsAsync(
            Guid userId,
            long languageId,
            CancellationToken ct = default)
        {
            var language = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;

            return context.Topics
                .Where(t => t.UserQuizTopics.Any(u => u.UserId == userId && u.LanguageId == languageId))
                .OrderBy(t => t.Order)
                .Select(t => new TopicItemDto
                {
                    Name = t.Names.Where(n => n.Language == language).Select(n => n.Text).FirstOrDefault()
                        ?? t.Names.Where(n => n.Language == "en").Select(n => n.Text).FirstOrDefault()
                        ?? t.Name,
                    Id = t.Id,
                    WordsCount = t.WordTopics.Count
                })
                .ToArrayAsyncEF(ct);
        }

        public Task<CefrLevelItemDto[]> GetUserCefrLevelsAsync(
            Guid userId,
            long languageId,
            CancellationToken ct = default)
        {
            return context.CefrLevels
                .Where(c => c.UserQuizCefrLevels.Any(u => u.UserId == userId && u.LanguageId == languageId))
                .OrderBy(c => c.Id)
                .Select(c => new CefrLevelItemDto
                {
                    Name = c.Name,
                    Id = c.Id,
                    WordsCount = c.Words.Count,
                })
                .ToArrayAsyncEF(ct);
        }

        public Task<int> GetQuestionsCountByFilterAsync(
            long languageId,
            long[] topicIds,
            long[] cefrLevelIds,
            CancellationToken ct = default)
        {
            var query = context.Translations
                .Where(x => x.LanguageId == languageId);

            if (topicIds.Length > 0)
                query = query.Where(x => x.Word.Topics
                    .Any(t => topicIds
                        .Any(topicId => t.TopicId == topicId)));
            
            if (cefrLevelIds.Length != 0)
                query = query.Where(x => cefrLevelIds
                    .Any(cefrLevelId => x.Word.CefrLevelId == cefrLevelId));
            
            return query.CountAsyncEF(ct);
        }

        public async Task<UserTopicItemDto[]> GetTopicsAsync(
            Guid userId,
            long languageId,
            long[] cefrLevelIds,
            CancellationToken ct = default)
        {
            var language = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;

            var topics = await context.Topics
                .Select(topic => new UserTopicItemDto
                {
                    Id = topic.Id,
                    WordsCount = topic.WordTopics
                        .Count(
                            wt => cefrLevelIds.Length == 0 || cefrLevelIds
                                .Any(cefrLevelId => wt.Word.CefrLevelId == cefrLevelId)),
                    Name = topic.Names.Where(n => n.Language == language).Select(n => n.Text).FirstOrDefault()
                        ?? topic.Names.Where(n => n.Language == "en").Select(n => n.Text).FirstOrDefault()
                        ?? topic.Name,
                    IsEnabled = topic.IsEnabled,
                    Order = topic.Order,
                    IsSelected = topic.UserQuizTopics
                        .Any(q => q.UserId == userId && q.LanguageId == languageId),
                })
                .ToArrayAsyncEF(ct);

            // A disabled topic and a topic without words (for the selected CEFR levels) are not offered. A selected
            // one stays on the screen anyway: it still filters the quiz, and the user has to be able to unselect it
            // (LAN-62).
            return topics
                .Where(x => x.IsSelected || (x.IsEnabled && x.WordsCount > 0))
                .OrderBy(x => x.Order)
                .ToArray();
        }

        public Task<UserCefrLevelItemDto[]> GetUserSelectedCefrLevelsAsync(
            Guid userId,
            long languageId,
            long[] topicIds,
            CancellationToken ct = default)
        {
            var query = context.CefrLevels.AsQueryable();
            
            return query
                .Select(cefrLevel => new UserCefrLevelItemDto
                {
                    Id = cefrLevel.Id,
                    WordsCount = cefrLevel.Words
                        .Count(w => topicIds.Length == 0 || w.Topics
                            .Any(t => topicIds
                                .Any(topicId => t.TopicId == topicId))),
                    Name = cefrLevel.Name,
                    IsSelected = cefrLevel.UserQuizCefrLevels
                        .Any(q => q.UserId == userId && q.LanguageId == languageId),
                })
                .OrderBy(x => x.Id)
                .Where(x => x.WordsCount > 0)
                .ToArrayAsyncEF(ct);
        }

        public Task ClearTopicsAsync(
            Guid userId,
            long languageId,
            CancellationToken ct = default)
        {
            return context.UserQuizTopics
                .Where(x => x.UserId == userId && x.LanguageId == languageId)
                .ExecuteDeleteAsync(ct);
        }

        public Task UpdateTopicAsync(
            Guid userId,
            long languageId,
            long topicId,
            bool enable,
            CancellationToken ct = default)
        {
            if (enable)
            {
                return context.UserQuizTopics
                    .Merge()
                    .Using([new UserQuizTopic { TopicId = topicId, UserId = userId, LanguageId = languageId }])
                    .OnTargetKey()
                    .InsertWhenNotMatched()
                    .MergeAsync(ct);
            }

            return context.UserQuizTopics
                .Where(x => x.UserId == userId && x.LanguageId == languageId && x.TopicId == topicId)
                .ExecuteDeleteAsync(ct);
        }

        public async Task<LearningDirection> GetDirectionAsync(
            Guid userId,
            long languageId,
            CancellationToken ct = default)
        {
            var direction = await context.UserLanguageSettings
                .Where(x => x.UserId == userId && x.LanguageId == languageId)
                .Select(x => (LearningDirection?)x.Direction)
                .FirstOrDefaultAsyncEF(ct);

            return direction ?? LearningDirection.LanguageToEnglish;
        }

        public Task SetDirectionAsync(
            Guid userId,
            long languageId,
            LearningDirection direction,
            CancellationToken ct = default)
        {
            return context.UserLanguageSettings
                .Merge()
                .Using([new UserLanguageSettings { UserId = userId, LanguageId = languageId, Direction = direction }])
                .OnTargetKey()
                .InsertWhenNotMatched()
                .UpdateWhenMatched((_, source) => new UserLanguageSettings { Direction = source.Direction })
                .MergeAsync(ct);
        }

        public async Task<bool> GetShowMeaningsAsync(
            Guid userId,
            long languageId,
            CancellationToken ct = default)
        {
            return await context.UserLanguageSettings
                .Where(x => x.UserId == userId && x.LanguageId == languageId)
                .Select(x => x.ShowMeanings)
                .FirstOrDefaultAsyncEF(ct);
        }

        public Task SetShowMeaningsAsync(
            Guid userId,
            long languageId,
            bool show,
            CancellationToken ct = default)
        {
            return context.UserLanguageSettings
                .Merge()
                .Using([new UserLanguageSettings { UserId = userId, LanguageId = languageId, ShowMeanings = show }])
                .OnTargetKey()
                .InsertWhenNotMatched()
                .UpdateWhenMatched((_, source) => new UserLanguageSettings { ShowMeanings = source.ShowMeanings })
                .MergeAsync(ct);
        }

        public Task UpdateCefrLevelAsync(
            Guid userId,
            long languageId,
            long cefrLevelId,
            bool enable,
            CancellationToken ct = default)
        {
            if (enable)
            {
                return context.UserQuizCefrLevels
                    .Merge()
                    .Using([new UserQuizCefrLevel { CefrLevelId = cefrLevelId, UserId = userId, LanguageId = languageId }])
                    .OnTargetKey()
                    .InsertWhenNotMatched()
                    .MergeAsync(ct);
            }

            return context.UserQuizCefrLevels
                .Where(x => x.UserId == userId && x.LanguageId == languageId && x.CefrLevelId == cefrLevelId)
                .ExecuteDeleteAsync(ct);
        }
    }
}