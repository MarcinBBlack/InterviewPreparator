using InterviewPreparator.Domain.Entities;
using System;
using System.Collections.Generic;
using System.Text;

namespace InterviewPreparator.Application.Interfaces.Repositories
{
    public interface ISessionRepository
    {
        Task Add(Session session, CancellationToken cancellationToken);
    }
}
