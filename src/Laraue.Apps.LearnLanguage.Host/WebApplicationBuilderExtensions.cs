using Laraue.Apps.LearnLanguage.AppServices.Services.Seasons;
using Laraue.Apps.LearnLanguage.AppServices.Services.Achievements;
using Laraue.Core.Extensions.Hosting.EfCore;
using Laraue.Apps.Identity.Internal.Contracts;
using Laraue.Apps.LearnLanguage.AppServices;
using Laraue.Apps.LearnLanguage.AppServices.Identity;
using Laraue.Apps.LearnLanguage.AppServices.Metrics;
using Laraue.Apps.LearnLanguage.AppServices.Options;
using Laraue.Apps.LearnLanguage.AppServices.Repositories;
using Laraue.Apps.LearnLanguage.AppServices.Services;
using Laraue.Apps.LearnLanguage.AppServices.Services.LearnModes;
using Laraue.Apps.LearnLanguage.AppServices.Services.Quiz;
using Laraue.Apps.LearnLanguage.AppServices.Services.Alphabet;
using Laraue.Apps.LearnLanguage.AppServices.Services.BotProfile;
using Laraue.Apps.LearnLanguage.AppServices.Services.Reminders;
using Laraue.Apps.LearnLanguage.AppServices.Services.Texts;
using Laraue.Apps.LearnLanguage.DataAccess;
using Laraue.Apps.LearnLanguage.DataAccess.Entities;
using Laraue.Core.DataAccess.Linq2DB.Extensions;
using Laraue.Core.DateTime.Services.Abstractions;
using Laraue.Core.DateTime.Services.Impl;
using Laraue.Telegram.NET.Authentication.Extensions;
using Laraue.Telegram.NET.Authentication.Services;
using Laraue.Telegram.NET.Core;
using Laraue.Telegram.NET.Core.Extensions;
using Laraue.Telegram.NET.Core.Middleware;
using Laraue.Telegram.NET.Localization;
using Laraue.Telegram.NET.Localization.Extensions;
using Laraue.Telegram.NET.UpdatesQueue.EFCore.PostgreSql.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Laraue.Apps.LearnLanguage.Host;

public static class WebApplicationBuilderExtensions
{
    extension(WebApplicationBuilder builder)
    {
        public WebApplicationBuilder AddTelegramOptions(string sectionName)
        {
            builder.Services.AddOptions<TelegramOptions>();
            builder.Services.Configure<TelegramOptions>(
                builder.Configuration.GetSection(sectionName));

            builder.Services.AddOptions<TelegramNetOptions>();
            builder.Services.Configure<TelegramNetOptions>(
                builder.Configuration.GetSection(sectionName));
            
            builder.Services.AddOptions<RoleUsers>();
            builder.Services.Configure<RoleUsers>(
                builder.Configuration.GetSection($"{sectionName}:UserNamesByRoles"));
            
            return builder;
        }
        
        public WebApplicationBuilder AddDatabaseServices(string connectionStringName)
        {
            var connection = GetConnection(builder, connectionStringName);
            
            builder.Services
                .AddDbContext<DatabaseContext>(opt =>
                {
                    opt.UseNpgsql(connection)
                        .UseSnakeCaseNamingConvention();
                })
                .AddLinq2Db();

            // Background jobs of Laraue.Core.Extensions.Hosting keep their state through IJobsDbContext.
            builder.Services.AddScoped<IJobsDbContext>(sp => sp.GetRequiredService<DatabaseContext>());
            builder.Services.AddScoped<DictionarySync>();

            return builder;
        }
        
        /// <summary>
        /// Registers the Laraue.Apps.Identity client. With "MockExternalServices" set (local
        /// development) an in-process fake is used, so Identity doesn't have to run locally.
        /// </summary>
        public WebApplicationBuilder AddIdentityServices()
        {
            builder.Services
                .AddOptions<IdentityOptions>()
                .Bind(builder.Configuration.GetSection(nameof(IdentityOptions)));

            builder.Services
                .AddGrpcClient<UserIdentityService.UserIdentityServiceClient>((sp, o) =>
                {
                    o.Address = new Uri(sp.GetRequiredService<IOptions<IdentityOptions>>().Value.GrpcUrl);
                })
                .AddInterceptor(() => new ServiceIdInterceptor(ServiceId.LearnLanguage));

            if (builder.Configuration.GetValue<bool>("MockExternalServices"))
            {
                builder.Services
                    .AddSingleton<UserIdentityService.UserIdentityServiceClient, FakeUserIdentityServiceClient>();
            }

            return builder;
        }

        public WebApplicationBuilder AddApplicationServices()
        {
            builder.Services
                .AddSingleton<IDateTimeProvider, DateTimeProvider>()
                .AddSingleton<IRandomizer, Randomizer>()
                .AddMetrics()
                .AddSingleton<LearnLanguageMetrics>()
                .AddTelegramCore()
                .AddEfCorePostgreSqlUpdatesQueue<DatabaseContext>()
                .AddTelegramMiddleware<HandleExceptionsMiddleware>()
                .AddTelegramMiddleware<AutoCallbackResponseMiddleware>()
                .AddTelegramRequestLocalization<LocalizationProvider>()
                .Configure<TelegramRequestLocalizationOptions>(opt =>
                {
                    opt.AvailableLanguages = InterfaceLanguage.Available.Select(x => x.Code).ToArray();
                    opt.DefaultLanguage = InterfaceLanguage.Default.Code;
                })
                .AddTelegramAuthentication<Guid, TelegramUserQueryService, RequestContext>();

            builder.Services.UseUserRolesProvider<StaticUserRoleProvider>();

            builder.Services
                .AddScoped<IMenuService, MenuService>()

                .AddScoped<IWordsRepository, WordsRepository>()

                .AddScoped<IStatsRepository, StatsRepository>()
                .AddScoped<IAdminRepository, AdminRepository>()

                .AddScoped<IUserSettingsService, UserSettingsService>()
                .AddScoped<ReminderSender>()
                .AddSingleton<IActivePlayersStats, ActivePlayersStats>()
                .AddScoped<IAchievementScores, AchievementScores>()
                .AddScoped<IAchievementService, AchievementService>()
                .AddScoped<IAchievementNotifier, AchievementNotifier>()
                .AddScoped<IAchievementChecker, AchievementChecker>()
                .AddScoped<IAchievementsScreen, AchievementsScreen>()
                .AddScoped<ISeasonService, SeasonService>()
                .AddScoped<ITrophyNotifier, TrophyNotifier>()
                .AddSingleton<IBotUsernameProvider, BotUsernameProvider>()
                .Configure<RemindersOptions>(builder.Configuration.GetSection("Reminders"))
                .AddScoped<BotProfileUpdater>()
                .Configure<BotProfileOptions>(builder.Configuration.GetSection("BotProfile"))
                .AddScoped<IUserRepository, UserRepository>()

                .AddScoped<ISelectLanguageService, SelectLanguageService>()

                .AddScoped<IStatsService, StatsService>()


                .AddScoped<IQuizService, QuizService>()
                .AddScoped<QuizService.IRepository, QuizService.Repository>()
                .AddScoped<IQuestionsGenerator, QuestionsGenerator>()
                .AddScoped<IAlphabetService, AlphabetService>()
                .AddScoped<ITextsService, TextsService>()
                .Configure<DeepSeekOptions>(builder.Configuration.GetSection("DeepSeek"));

            builder.Services
                .AddHttpClient<IAiTextGenerator, DeepSeekTextGenerator>((provider, httpClient) =>
                {
                    var deepSeek = provider.GetRequiredService<IOptions<DeepSeekOptions>>().Value;
                    // The generator is built for every host (the quiz results ask whether texts are available),
                    // also for one with no DeepSeek section: it is never called while the feature is off.
                    if (!string.IsNullOrWhiteSpace(deepSeek.BaseUrl))
                        httpClient.BaseAddress = new Uri(deepSeek.BaseUrl.TrimEnd('/') + "/");

                    if (deepSeek.TimeoutSeconds > 0)
                        httpClient.Timeout = TimeSpan.FromSeconds(deepSeek.TimeoutSeconds);
                });

            builder.Services.AddControllers();

            return builder;
        }

        private string? GetConnection(string connectionStringName)
        {
            return builder.Configuration.GetConnectionString(connectionStringName);
        }
    }
}