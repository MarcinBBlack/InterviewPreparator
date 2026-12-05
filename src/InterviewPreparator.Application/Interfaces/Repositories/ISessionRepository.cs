using InterviewPreparator.Domain.Entities;
using System;
using System.Collections.Generic;
using System.Text;

namespace InterviewPreparator.Application.Interfaces.Repositories
{
    public interface ISessionRepository
    {
        void Add(Session session, CancellationToken cancellationToken   );
    }
}
