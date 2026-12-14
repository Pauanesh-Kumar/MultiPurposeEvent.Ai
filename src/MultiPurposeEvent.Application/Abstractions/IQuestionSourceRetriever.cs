using MultiPurposeEvent.Application.Features;

namespace MultiPurposeEvent.Application.Abstractions;

public interface IQuestionSourceRetriever
{
    Task<IReadOnlyList<QuestionSource>> RetrieveAsync(string question, IReadOnlyList<QuestionSource> sources, CancellationToken cancellationToken);
}
