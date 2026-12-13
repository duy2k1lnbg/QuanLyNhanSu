using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Bu.Services.AI_Services.Core;
using Bu.Services.AI_Services.Vector;
using NUnit.Framework;

namespace HRMS.Tests
{
    [TestFixture]
    public class QdrantConfigurationRegressionTests
    {
        private sealed class Handler : HttpMessageHandler
        {
            public readonly List<Uri> Requests = new List<Uri>();
            public Action<HttpRequestMessage> OnRequest;

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                Requests.Add(request.RequestUri);
                OnRequest?.Invoke(request);
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(request.Method == HttpMethod.Get ? "{}" : "{\"result\":[]}")
                });
            }
        }

        private static Task<VectorSearchResult> Search(QdrantService service) =>
            service.SearchScopedAsync("configuration regression", new VectorBusinessFilter(),
                new VectorSecurityFilter { IsAdmin = true, EffectiveScope = "ALL" }, new float[] { 1, 0 });

        [Test]
        public async Task SearchUsesSnapshotUrlAndExistingServiceFollowsUpdates()
        {
            var snapshot = new AiConfigurationSnapshot { QdrantUrl = "http://qdrant-config-a.test:6333/", Version = 1 };
            var handler = new Handler();
            using (var client = new HttpClient(handler))
            {
                var service = new QdrantService(null, client, () => snapshot);
                Assert.AreEqual(VectorSearchStatus.NoMatch, (await Search(service)).Status);
                snapshot = new AiConfigurationSnapshot { QdrantUrl = "http://qdrant-config-b.test:6333", Version = 2 };
                Assert.AreEqual(VectorSearchStatus.NoMatch, (await Search(service)).Status);
                CollectionAssert.AreEqual(new[] {
                    "qdrant-config-a.test", "qdrant-config-a.test", "qdrant-config-b.test", "qdrant-config-b.test"
                }, handler.Requests.ConvertAll(uri => uri.Host));
                Assert.AreEqual(snapshot.QdrantUrl, service.QdrantUrl);
            }
        }

        [Test]
        public async Task ConfigurationChangeBetweenCollectionCheckAndSearchDoesNotMixServers()
        {
            var snapshot = new AiConfigurationSnapshot { QdrantUrl = "http://qdrant-before.test:6333" };
            var handler = new Handler {
                OnRequest = request => {
                    if (request.Method == HttpMethod.Get)
                        snapshot = new AiConfigurationSnapshot { QdrantUrl = "http://qdrant-after.test:6333", Version = 2 };
                }
            };
            using (var client = new HttpClient(handler))
            {
                var service = new QdrantService(null, client, () => snapshot);
                await Search(service);
                CollectionAssert.AreEqual(new[] { "qdrant-before.test", "qdrant-before.test" },
                    handler.Requests.ConvertAll(uri => uri.Host));
                await Search(service);
                Assert.AreEqual("qdrant-after.test", handler.Requests[2].Host);
                Assert.AreEqual("qdrant-after.test", handler.Requests[3].Host);
            }
        }

        [Test]
        public async Task OfflineOldEndpointDoesNotDisableReplacementEndpoint()
        {
            var snapshot = new AiConfigurationSnapshot { QdrantUrl = "http://qdrant-offline.test:6333" };
            var handler = new Handler {
                OnRequest = request => {
                    if (request.RequestUri.Host == "qdrant-offline.test")
                        throw new HttpRequestException("Synthetic old endpoint failure");
                }
            };
            using (var client = new HttpClient(handler))
            {
                var service = new QdrantService(null, client, () => snapshot);
                Assert.IsEmpty(await service.SearchAsync("mark old endpoint offline"));
                Assert.AreEqual(VectorSearchStatus.Unavailable, (await Search(service)).Status);
                Assert.AreEqual(1, handler.Requests.Count);
                snapshot = new AiConfigurationSnapshot { QdrantUrl = "http://qdrant-replacement.test:6333", Version = 2 };
                Assert.AreEqual(VectorSearchStatus.NoMatch, (await Search(service)).Status);
                Assert.AreEqual(3, handler.Requests.Count);
                Assert.AreEqual("qdrant-replacement.test", handler.Requests[1].Host);
                Assert.AreEqual("qdrant-replacement.test", handler.Requests[2].Host);
            }
        }

        [TestCase("remove")]
        [TestCase("indexes")]
        public async Task MaintenanceRequestsUseTheSameConfiguredEndpoint(string operation)
        {
            var handler = new Handler();
            using (var client = new HttpClient(handler))
            {
                var service = new QdrantService(null, client,
                    () => new AiConfigurationSnapshot { QdrantUrl = "http://qdrant-maintenance.test:6333" });
                if (operation == "remove") await service.RemoveByEmployeeIdAsync(123);
                else await service.EnsurePayloadIndexesAsync();
                Assert.IsNotEmpty(handler.Requests);
                Assert.That(handler.Requests, Has.All.Matches<Uri>(uri => uri.Host == "qdrant-maintenance.test"));
            }
        }

        [Test]
        public async Task MissingSecurityContextDoesNotReadConfigurationOrContactQdrant()
        {
            var handler = new Handler();
            using (var client = new HttpClient(handler))
            {
                var service = new QdrantService(null, client, () => {
                    Assert.Fail("Configuration must not be resolved for a forbidden request.");
                    return null;
                });
                var result = await service.SearchScopedAsync("forbidden", new VectorBusinessFilter(), null, new float[] { 1, 0 });
                Assert.AreEqual(VectorSearchStatus.Forbidden, result.Status);
                Assert.IsEmpty(handler.Requests);
            }
        }

        [Test]
        public async Task DatabaseFailureUsesTheSameFallbackAsConfigurationApi()
        {
            var coordinator = new AiConfigurationCoordinator(() => {
                throw new InvalidOperationException("Synthetic database unavailable");
            });
            var displayed = coordinator.CurrentSnapshot;
            Assert.False(coordinator.IsDatabaseAvailable);
            var handler = new Handler();
            using (var client = new HttpClient(handler))
            {
                var service = new QdrantService(null, client, () => coordinator.CurrentSnapshot);
                Assert.AreEqual(displayed.QdrantUrl, service.QdrantUrl);
                await Search(service);
                Assert.That(handler.Requests, Has.All.Matches<Uri>(uri =>
                    uri.GetLeftPart(UriPartial.Authority) == displayed.QdrantUrl));
            }
        }
    }
}
