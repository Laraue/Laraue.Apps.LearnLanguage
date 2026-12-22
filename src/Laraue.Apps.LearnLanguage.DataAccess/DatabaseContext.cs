using Laraue.Apps.LearnLanguage.DataAccess.Entities;
using Laraue.Apps.LearnLanguage.DataAccess.Extensions;
using Laraue.Core.Extensions.Hosting.EfCore;
using Laraue.Telegram.NET.UpdatesQueue.EFCore;
using Laraue.Telegram.NET.UpdatesQueue.EFCore.DataAccess;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Laraue.Apps.LearnLanguage.DataAccess;

public class DatabaseContext : DbContext, IUpdatesQueueDbContext, IJobsDbContext
{
    public DatabaseContext(DbContextOptions options) 
        : base(options)
    {
    }
    
    public DbSet<WordLanguage> Languages { get; init; }
    
    public DbSet<Word> Words { get; init; }
    
    public DbSet<CefrLevel> CefrLevels { get; init; }
    
    public DbSet<UserQuizCefrLevel> UserQuizCefrLevels { get; init; }
    
    public DbSet<UserQuizTopic> UserQuizTopics { get; init; }

    public DbSet<UserLanguageSettings> UserLanguageSettings { get; init; }

    public DbSet<Topic> Topics { get; init; }

    public DbSet<TopicName> TopicNames { get; init; }
    
    public DbSet<WordTopic> WordTopics { get; init; }
    
    public DbSet<Translation> Translations { get; init; }
    
    public DbSet<User> Users { get; init; }
    
    public DbSet<LearnedTranslation> LearnedTranslations { get; init; }

    public DbSet<UserQuiz> UserQuizzes { get; init; }

    public DbSet<UserQuizQuestion> UserQuizQuestions { get; init; }

    public DbSet<Script> Scripts { get; init; }

    public DbSet<Letter> Letters { get; init; }

    public DbSet<LetterQuiz> LetterQuizzes { get; init; }

    public DbSet<LetterQuizQuestion> LetterQuizQuestions { get; init; }

    public DbSet<LearnedLetter> LearnedLetters { get; init; }

    public DbSet<Update> Updates { get; set; }
    
    public DbSet<FailedUpdate> FailedUpdates { get; set; }

    public DbSet<DictionaryVersion> DictionaryVersions { get; init; }

    public DbSet<Reminder> Reminders { get; init; }

    public DbSet<GeneratedText> GeneratedTexts { get; init; }

    public DbSet<TextDraft> TextDrafts { get; init; }

    public DbSet<BotProfileState> BotProfileStates { get; init; }

    public DbSet<UserAchievement> UserAchievements { get; init; }
    public DbSet<UserAchievementScore> UserAchievementScores { get; init; }

    public DbSet<Season> Seasons { get; init; }

    public DbSet<UserTrophy> UserTrophies { get; init; }

    /// <summary>
    /// Last and next run of each background job of Laraue.Core.Extensions.Hosting, kept across restarts.
    /// </summary>
    public DbSet<JobStateEntity> JobStates { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasPostgresExtension("uuid-ossp");

        modelBuilder.Entity<WordTopic>()
            .HasKey(x => new { x.WordId, x.TopicId });

        modelBuilder.Entity<TopicName>()
            .HasKey(x => new { x.TopicId, x.Language });

        modelBuilder.Entity<TopicName>()
            .HasOne(x => x.Topic)
            .WithMany(x => x.Names)
            .HasForeignKey(x => x.TopicId);

        modelBuilder.Entity<Topic>()
            .HasIndex(x => x.Name)
            .IsUnique();
        
        modelBuilder.Entity<Word>()
            .HasIndex(x => x.Text);

        modelBuilder.Entity<Translation>()
            .HasKey(x => new { x.WordId, x.LanguageId });

        modelBuilder.Entity<User>()
            .HasIndex(x => x.GlobalUserId)
            .IsUnique();

        modelBuilder.Entity<UserQuizCefrLevel>()
            .HasKey(x => new { x.UserId, x.LanguageId, x.CefrLevelId });

        modelBuilder.Entity<UserQuizTopic>()
            .HasKey(x => new { x.UserId, x.LanguageId, x.TopicId });

        modelBuilder.Entity<UserLanguageSettings>()
            .HasKey(x => new { x.UserId, x.LanguageId });
        
        modelBuilder.Entity<Translation>()
            .HasForeignKeyToWord(x => x.Translations);

        modelBuilder.Entity<LearnedTranslation>()
            .HasKey(x => new { x.WordId, x.LanguageId, x.UserId });
        
        modelBuilder.Entity<LearnedTranslation>()
            .HasForeignKeyToTranslation(x => x.LearnedTranslations)
            .HasForeignKeyToWord(x => x.LearnedTranslations);
        
        modelBuilder.Entity<LearnedTranslation>()
            .HasIndex(x => new { x.UserId, x.LearnedAt });
        
        modelBuilder.Entity<UserQuiz>()
            .HasIndex(x => x.UserId);
        
        modelBuilder.Entity<UserQuiz>()
            .HasIndex(x => x.LanguageId);
        
        modelBuilder.Entity<UserQuizQuestion>()
            .HasIndex(x => x.QuizId);
        
        modelBuilder.Entity<UserQuizQuestion>()
            .HasIndex(x => x.WordId);

        // The leaderboard counts answers of a period across all users.
        modelBuilder.Entity<UserQuizQuestion>()
            .HasIndex(x => x.AnsweredAt);
        
        modelBuilder.Entity<Reminder>()
            .HasIndex(x => new { x.UserId, x.SentAt });

        modelBuilder.Entity<GeneratedText>()
            .HasIndex(x => new { x.UserId, x.CreatedAt });

        modelBuilder.Entity<TextDraft>()
            .HasKey(x => new { x.UserId, x.LanguageId });

        modelBuilder.Entity<TextDraft>()
            .HasOne<User>()
            .WithMany()
            .HasForeignKey(x => x.UserId);

        modelBuilder.Entity<UserAchievement>()
            .HasKey(x => new { x.UserId, x.Achievement, x.Level });

        modelBuilder.Entity<UserAchievementScore>()
            .HasKey(x => x.UserId);

        modelBuilder.Entity<UserAchievementScore>()
            .HasOne(x => x.User)
            .WithMany()
            .HasForeignKey(x => x.UserId);

        // In the order of the leaderboard by achievement points.
        modelBuilder.Entity<UserAchievementScore>()
            .HasIndex(x => new { x.Points, x.ReachedAt, x.UserId })
            .IsDescending(true, false, false);

        // Each week and month is recorded once.
        modelBuilder.Entity<Season>()
            .HasIndex(x => new { x.Type, x.StartsAt })
            .IsUnique();

        // One trophy per user and season.
        modelBuilder.Entity<UserTrophy>()
            .HasKey(x => new { x.UserId, x.SeasonId });

        // The achievements job looks up users waiting for a check: only those rows are indexed.
        modelBuilder.Entity<User>()
            .HasIndex(x => x.AchievementsCheckRequestedAt)
            .HasFilter("achievements_check_requested_at IS NOT NULL");

        // How many players have a level of an achievement, for its rarity.
        modelBuilder.Entity<UserAchievement>()
            .HasIndex(x => new { x.Achievement, x.Level });

        // The job name is unique: one row per job.
        modelBuilder.Entity<JobStateEntity>()
            .HasKey(x => x.JobName);

        modelBuilder.Entity<Script>()
            .HasIndex(x => x.LanguageId);

        modelBuilder.Entity<Letter>()
            .HasIndex(x => new { x.ScriptId, x.Name })
            .IsUnique();

        modelBuilder.Entity<LetterQuiz>()
            .HasIndex(x => new { x.UserId, x.Status });

        modelBuilder.Entity<LetterQuizQuestion>()
            .HasIndex(x => x.QuizId);

        modelBuilder.Entity<LearnedLetter>()
            .HasKey(x => new { x.UserId, x.LetterId });

        AddSeedData(modelBuilder);
    }
    
    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
        optionsBuilder.ConfigureWarnings(warnings =>
            warnings.Ignore(RelationalEventId.PendingModelChangesWarning));
    }

    private void AddSeedData(ModelBuilder modelBuilder)
    {
        var partsOfSpeech = DefaultContextData.GetPartOfSpeeches();
        var wordLanguages = DefaultContextData.GetWordLanguages();
        
        modelBuilder.Entity<WordLanguage>().HasData(wordLanguages.Items);
        modelBuilder.Entity<CefrLevel>().HasData(DefaultContextData.CefrLevels.Items);
        modelBuilder.Entity<PartOfSpeech>().HasData(partsOfSpeech.Items);

        // Topics, scripts and letters come from topics.json and letters.json through DictionarySync, like the words.
    }
}