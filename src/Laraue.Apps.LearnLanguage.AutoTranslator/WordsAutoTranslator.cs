using Laraue.Apps.LearnLanguage.AutoTranslator.Services;
using Laraue.Apps.LearnLanguage.DataAccess;
using Laraue.Core.DataAccess.Contracts;
using Microsoft.Extensions.Logging;

namespace Laraue.Apps.LearnLanguage.AutoTranslator;

public interface IWordsAutoTranslator
{
    Task RunAsync();
}

public class WordsAutoTranslator(
    IWordsService wordsService,
    ILogger<WordsAutoTranslator> logger,
    IAutoTranslator autoTranslator) : IWordsAutoTranslator
{
    public async Task RunAsync()
    {
        var result = await wordsService.GetWordsAsync(new GetWordsRequest
        {
            Pagination = new PaginationData
            {
                PerPage = 1_000_000,
                Page = 0
            }
        });

        for (var index = 0; index < result.Data.Count; index++)
        {
            var word = result.Data[index];
            logger.LogInformation("See '{Word}'", word.Word);

            var existsTranslationLanguages = word.Translations
                .Where(t => !string.IsNullOrEmpty(t.Text))
                .Select(t => t.Language);

            var allTranslationLanguages = DefaultContextData.GetWordLanguages()
                .Items
                .Select(t => t.Name)
                .Except(["en"]);

            var missingTranslationLanguages = allTranslationLanguages.Except(existsTranslationLanguages).ToArray();

            if (missingTranslationLanguages.Length > 0)
            {
                logger.LogInformation(
                    "Try to translate '{Word}' to '[{Languages}]' {Current}/{Total}",
                    word.Word,
                    string.Join(", ", missingTranslationLanguages),
                    index + 1,
                    result.Data.Count);

                var translationResult = await autoTranslator.TranslateAsync(new TranslationData
                {
                    FromLanguage = "en",
                    ToLanguages = missingTranslationLanguages,
                    Word = word.Word,
                    PartOfSpeech = word.PartOfSpeech,
                });

                var newWord = new UpdateWordDto
                {
                    Id = word.Id,
                    Word = word.Word,
                    CefrLevel = word.CefrLevel,
                    PartOfSpeech = word.PartOfSpeech,
                    Transcription = translationResult.Transcription,
                    Meaning = translationResult.Meaning,
                    Frequency = translationResult.Frequency,
                };

                logger.LogInformation("Update word {Word}", newWord);

                await wordsService.UpsertWordAsync(newWord);

                foreach (var translationResultItem in translationResult.Items)
                {
                    logger.LogInformation(
                        "Update translation '{Translation}'",
                        translationResultItem);

                    await wordsService.UpsertTranslationAsync(
                        word.Id,
                        new UpdateTranslationDto(
                            translationResultItem.Key,
                            translationResultItem.Value.Translation!,
                            translationResultItem.Value.Transcription));
                }
            }
        }
    }
}