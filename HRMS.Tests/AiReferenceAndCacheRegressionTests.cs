using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Bu.Services.AI_Services.Core;
using Bu.Services.AI_Services.Interfaces;
using Bu.Services.AI_Services.Memory;
using Bu.Services.AI_Services.Security;
using Bu.Services.AI_Services.Vector;
using Bu.Tests;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace HRMS.Tests
{
    [TestFixture]
    public class AiPolicyReferenceRegressionTests
    {
        private const string Topic = "Quy định chấm công và quy trình sửa công của công ty như thế nào?";
        private QueryUnderstandingService Understanding() => new QueryUnderstandingService(
            new FakeClockProvider(new DateTime(2026,10,15,8,0,0,DateTimeKind.Utc)), new EntityResolver(new FakeEntityLookupProvider()));

        [TestCase("Nội quy lao động và quy tắc ứng xử trong công ty gồm những gì?")]
        [TestCase("Quy định chấm công và quy trình sửa công của công ty như thế nào?")]
        [TestCase("Ai có thẩm quyền phê duyệt yêu cầu sửa công?")]
        public void ProceduralQuestionsUsePolicyInsteadOfGeneralChatOrSql(string question)
        {
            var result = Understanding().UnderstandQuery(question, AiTestContexts.All());
            Assert.AreEqual("POLICY", result.Domain);
            Assert.AreEqual(QuerySupportStatus.Supported, result.SupportStatus);
            Assert.That(result.PolicyQuery, Is.Not.Empty);
        }

        [TestCase("Ai có thẩm quyền phê duyệt yêu cầu đó")]
        [TestCase("Đơn này do ai duyệt?")]
        [TestCase("Quy trình đó thực hiện thế nào?")]
        [TestCase("Nội dung trên áp dụng cho ai?")]
        [TestCase("Cái đó thực hiện như thế nào?")]
        [TestCase("Việc này ai phê duyệt?")]
        public void ReferencesUseThePreviousUserTopicAndFreshRetrieval(string followUp)
        {
            var service = Understanding(); var ctx = AiTestContexts.All();
            var first = service.UnderstandQuery(Topic, ctx);
            var next = service.UnderstandQuery(followUp, ctx, first);
            Assert.AreEqual("POLICY", next.Domain);
            Assert.AreEqual(QuerySupportStatus.Supported, next.SupportStatus);
            Assert.AreEqual(Topic, next.PolicyTopic);
            StringAssert.Contains(Topic, next.PolicyQuery);
            StringAssert.Contains(followUp, next.PolicyQuery);
            Assert.IsEmpty(next.Entities);
        }

        [Test]
        public void MissingOrAmbiguousAntecedentRequiresClarification()
        {
            var service = Understanding(); var ctx = AiTestContexts.All();
            var missing = service.UnderstandQuery("Ai phê duyệt yêu cầu đó?", ctx);
            Assert.AreEqual(QuerySupportStatus.NeedsClarification, missing.SupportStatus);
            Assert.AreEqual("POLICY_TOPIC", missing.Clarification.Field);
            var broad = service.UnderstandQuery("Quy chế nghỉ phép, đổi ca và nghỉ lễ của công ty?", ctx);
            var next = service.UnderstandQuery("Ai phê duyệt yêu cầu đó?", ctx, broad);
            Assert.AreEqual(QuerySupportStatus.NeedsClarification, next.SupportStatus);
            Assert.AreEqual(4, next.Clarification.Options.Count);
        }

        [TestCase("Cái đó thực hiện như thế nào?")]
        [TestCase("Quy định đó áp dụng cho ai?")]
        public void GenericReferenceWithoutContextAsksInsteadOfCallingGeneralChat(string question)
        {
            var result=Understanding().UnderstandQuery(question,AiTestContexts.All());
            Assert.AreEqual(QuerySupportStatus.NeedsClarification,result.SupportStatus);
            Assert.AreEqual("REFERENCE_TOPIC",result.Clarification.Field);
            Assert.AreEqual(ExecutionStrategy.NeedsClarification,new QueryPlanner().CreatePlan(result,AiTestContexts.All()).Strategy);
        }

        [Test]
        public void ExplicitNewTopicDoesNotInheritOldPolicy()
        {
            var service = Understanding(); var ctx = AiTestContexts.All();
            var first = service.UnderstandQuery(Topic, ctx);
            var next = service.UnderstandQuery("Quy chế nghỉ phép của công ty?", ctx, first);
            StringAssert.DoesNotContain("sửa công", next.PolicyQuery);
        }

        private sealed class Llm : ILlmService
        {
            public int GeneralCalls;
            public string LastGroundedQuestion; public string LastGroundedHistory;
            public Task<string> GenerateGroundedAnswerAsync(string q,string f,string h=null,CancellationToken ct=default)
            { LastGroundedQuestion=q; LastGroundedHistory=h; return Task.FromResult("Trưởng bộ phận phê duyệt theo quy trình [E1]."); }
            public Task<string> GenerateGeneralChatAsync(string q,string h=null,CancellationToken ct=default)
            { GeneralCalls++; return Task.FromResult("Phản hồi hội thoại chung."); }
            public Task<string> AskSql(string p)=>Task.FromResult<string>(null);
            public Task<string> AskIntent(string p)=>Task.FromResult<string>(null);
            public Task<string> AskChat(string c,string q,string h,Action<string> a=null)=>Task.FromResult<string>(null);
            public Task<float[]> GetEmbedding(string text,CancellationToken ct=default)=>Task.FromResult(new float[]{1,0});
            public Task<string> AskStructuredJsonAsync(string p,string s,CancellationToken ct=default)=>Task.FromResult<string>(null);
        }
        private sealed class Vector : IVectorService
        {
            public readonly List<string> Queries = new List<string>();
            public Task<VectorSearchResult> SearchScopedAsync(string q,VectorBusinessFilter b,VectorSecurityFilter s,float[] e=null,CancellationToken ct=default)
            {
                Queries.Add(q);
                return Task.FromResult(new VectorSearchResult {Status=VectorSearchStatus.Success, Hits=new List<VectorHit>{
                    new VectorHit {PointId="ref-test",SourceId="SOP-01",ClauseId="SOP-01/DUYET",Version="1",
                        TenantId="1",IsAuthorized=true,Score=.9f,TotalChunks=1,ChunkIndex=0,
                        DocumentTitle="Quy trình điều chỉnh công (demo)",Title="Thẩm quyền duyệt",
                        Text="Yêu cầu điều chỉnh công được trưởng bộ phận kiểm tra và phê duyệt."}
                }});
            }
            public void Add(string t,string tag="GENERAL")=>throw new NotSupportedException();
            public void Add(string t,string tag,int? id)=>throw new NotSupportedException();
            public List<string> Search(string q,string tag=null)=>throw new NotSupportedException();
            public void Clear()=>throw new NotSupportedException();
            public void RemoveByEmployeeId(int id)=>throw new NotSupportedException();
            public void SyncEmployeeData(int id)=>throw new NotSupportedException();
        }
        [Test]
        public async Task ConversationFollowsPolicyAndDoesNotLeakTopicIntoAnotherSession()
        {
            var clock=new FakeClockProvider(new DateTime(2026,10,15,8,0,0,DateTimeKind.Utc));
            var ctx=AiTestContexts.All(); ctx.MaCty="1";
            ctx.Capabilities["POLICY_LOOKUP"]=new AiPolicyCapability {CapabilityCode="POLICY_LOOKUP",Enabled=true,SourceView="hrms_knowledge_active"};
            var llm=new Llm();var vector=new Vector();var sql=new RegressionSqlExecutor();
            var service=new AiExecutionService(Understanding(),sqlExecutor:sql,conversationManager:new ConversationStateManager(clock),
                cacheCoordinator:new AiCacheCoordinator(clock),clock:clock,llmService:llm,vectorService:vector);
            var first=await service.ProcessChatAsync(Topic,ctx,"policy-a");
            Assert.AreEqual("answered",first.Status);
            var second=await service.ProcessChatAsync("Ai phê duyệt yêu cầu đó?",ctx,"policy-a");
            Assert.AreEqual("answered",second.Status);
            Assert.AreEqual(2,vector.Queries.Count);StringAssert.Contains(Topic,vector.Queries[1]);
            StringAssert.Contains(Topic,llm.LastGroundedHistory); Assert.AreEqual("Ai phê duyệt yêu cầu đó?",llm.LastGroundedQuestion);
            Assert.AreEqual(0,llm.GeneralCalls);Assert.AreEqual(0,sql.Calls);
            var other=await service.ProcessChatAsync("Ai phê duyệt yêu cầu đó?",ctx,"policy-b");
            Assert.AreEqual("needs_clarification",other.Status);
            Assert.AreEqual(2,vector.Queries.Count);
            var choice=other.Clarification.Options.First(o=>o.Label=="điều chỉnh công");
            var resolved=await service.ProcessChatAsync("",ctx,"policy-b",optionToken:choice.Token,
                expectedConversationVersion:other.ConversationVersion,clarificationId:other.Clarification.ClarificationId);
            Assert.AreEqual("answered",resolved.Status);
            StringAssert.Contains("điều chỉnh công",vector.Queries.Last());
        }

        [Test]
        public void TextReplyResolvesThePendingPolicyQuestion()
        {
            var service=Understanding();var ctx=AiTestContexts.All();
            var pending=service.UnderstandQuery("Ai phê duyệt yêu cầu đó?",ctx);
            var result=service.UnderstandQuery("sửa công",ctx,pending,pending.Clarification);
            Assert.AreEqual(QuerySupportStatus.Supported,result.SupportStatus);
            StringAssert.Contains("điều chỉnh công",result.PolicyQuery);
        }

        private sealed class ModelHandler : HttpMessageHandler
        {
            public string Answer; public string RequestSystem;
            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
            {
                var body=JObject.Parse(await request.Content.ReadAsStringAsync());RequestSystem=body["system"]?.ToString();
                return new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(
                    new JObject {["model"]="qwen2.5:7b",["response"]=Answer}.ToString())};
            }
        }
        [TestCase(false)]
        [TestCase(true)]
        public async Task UnexpectedChineseOutputIsRejectedForBothChatAndGroundedAnswers(bool grounded)
        {
            var handler=new ModelHandler {Answer="Thẩm quyền phê duyệt yêu cầu需要根据具体情况和公司规定来回答。"};
            using(var client=new HttpClient(handler))
            {
                var llm=new OllamaService(null,(k,f)=>f,client,()=>new AiConfigurationSnapshot {AiModel="qwen2.5:7b"});
                var answer=grounded ? await llm.GenerateGroundedAnswerAsync("Ai duyệt?","Trưởng bộ phận duyệt [E1].")
                    : await llm.GenerateGeneralChatAsync("Xin giải thích bằng tiếng Việt.");
                Assert.IsNull(answer);StringAssert.Contains("tiếng Việt",handler.RequestSystem);
            }
        }
        [Test]
        public async Task VietnameseOutputWithASuppliedForeignNameIsPreserved()
        {
            var handler=new ModelHandler {Answer="Nhân viên 王小明先生 được nhắc trong câu hỏi."};
            using(var client=new HttpClient(handler))
            {
                var llm=new OllamaService(null,(k,f)=>f,client,()=>new AiConfigurationSnapshot {AiModel="qwen2.5:7b"});
                Assert.AreEqual(handler.Answer,await llm.GenerateGroundedAnswerAsync("Tra cứu 王小明先生","Tên: 王小明先生"));
            }
        }
    }

    [TestFixture]
    public class AiCacheObservabilityRegressionTests
    {
        [Test]
        public async Task RepeatedEmbeddingIsAHitAndReturnedArraysCannotPoisonCache()
        {
            var cache=new AiCacheCoordinator();int calls=0;
            Func<Task<float[]>> load=()=>{calls++;return Task.FromResult(new float[]{1,2});};
            var first=await cache.GetOrComputeEmbeddingAsync("same query","model-digest",load);
            first[0]=99;
            var second=await cache.GetOrComputeEmbeddingAsync("same query","model-digest",load);
            Assert.AreEqual(1,calls);Assert.AreEqual(1,second[0]);
            var metrics=cache.GetEmbeddingMetrics();
            Assert.AreEqual(1,metrics["hits"]);Assert.AreEqual(1,metrics["loads"]);Assert.AreEqual(1,metrics["published"]);
            await cache.GetOrComputeEmbeddingAsync("same query","different-digest",load);
            Assert.AreEqual(2,calls);
        }
        [Test]
        public async Task ConcurrentEmbeddingWaitersShareOneActualModelCall()
        {
            var cache=new AiCacheCoordinator();var gate=new TaskCompletionSource<bool>();int calls=0;
            Func<Task<float[]>> load=async()=>{Interlocked.Increment(ref calls);await gate.Task;return new float[]{1,2};};
            var requests=Enumerable.Range(0,10).Select(i=>cache.GetOrComputeEmbeddingAsync("burst","v1",load)).ToArray();
            gate.SetResult(true);await Task.WhenAll(requests);
            Assert.AreEqual(1,calls);Assert.AreEqual(9,cache.GetEmbeddingMetrics()["coalesced"]);
        }
        [Test]
        public async Task InvalidVectorIsNotCachedAndTheNextCallCanRecover()
        {
            var cache=new AiCacheCoordinator();int calls=0;
            Func<Task<float[]>> load=()=>Task.FromResult(++calls==1?new[]{float.NaN}:new float[]{1});
            await cache.GetOrComputeEmbeddingAsync("query","v1",load);
            var result=await cache.GetOrComputeEmbeddingAsync("query","v1",load);
            Assert.AreEqual(2,calls);Assert.AreEqual(1,result[0]);Assert.AreEqual(1,cache.GetEmbeddingMetrics()["rejected"]);
        }
        [Test]
        public async Task ResultCacheHitsExpiresAndCountsSensitiveBypasses()
        {
            var clock=new FakeClockProvider(new DateTime(2026,10,15,8,0,0,DateTimeKind.Utc));var cache=new AiCacheCoordinator(clock);int calls=0;
            Func<Task<RenderedResponse>> load=()=>{calls++;return Task.FromResult(new RenderedResponse{Status="answered",Answer="Count: 10"});};
            await cache.GetOrExecuteResultAsync("count",false,load);await cache.GetOrExecuteResultAsync("count",false,load);
            Assert.AreEqual(1,calls);Assert.AreEqual(1,cache.GetResultMetrics()["hits"]);
            clock.Advance(TimeSpan.FromSeconds(AiCacheCoordinator.ResultTtlSeconds+1));
            await cache.GetOrExecuteResultAsync("count",false,load);Assert.AreEqual(2,calls);
            await cache.GetOrExecuteResultAsync("payroll",true,load);await cache.GetOrExecuteResultAsync("payroll",true,load);
            Assert.AreEqual(4,calls);Assert.AreEqual(2,cache.GetResultMetrics()["bypasses"]);
        }
    }
}
