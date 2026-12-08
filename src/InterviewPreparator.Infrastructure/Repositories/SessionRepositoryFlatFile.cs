using InterviewPreparator.Application.Interfaces.Repositories;
using InterviewPreparator.Domain.Entities;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace InterviewPreparator.Infrastructure.Repositories
{
    public class SessionRepositoryFlatFile : ISessionRepository
    {
        public Task AddAsync(Session session, CancellationToken cancellationToken)
        {
            using var stream = new StreamWriter($"session_{DateTime.UtcNow.ToString("yyyyMMdd_HHmmss")}.txt");
            JsonSerializer.Serialize(stream.BaseStream, session, JsonTypeInfo.CreateJsonTypeInfo<Session>( new JsonSerializerOptions()));
            return Task.CompletedTask;
        }
    }
}
