using System;
using System.Collections.Generic;
using System.Text;

namespace Tests
{
    [CollectionDefinition(Options.PostgresCollection)]
    public sealed class PostgresCollection : ICollectionFixture<PostgresFixture>
    {
    }
}
