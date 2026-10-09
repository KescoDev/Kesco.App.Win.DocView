using System.Collections.Immutable;
using System.Data;
using System.Text.Json;
using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Persistence.SqlServer;
using DocView.Presentation.Core;

namespace DocView.Tests.RuntimeSettings;

public sealed class LegacyLaunchChoiceTests
{
    private static LegacyLaunchCandidate Candidate(int id=1,bool form=false)=>new(id,"name","type","number",null,form);
    [Fact]
    public void SimilarSourceFieldsSurviveParserAndWireRoundtripIncludingOldEmptyPersonList()
    {
        var decoded=LegacyLaunchDecoder.Decode("<checksimilar type='4' number='raw' personids='7,8' usepersonids='2' return='1' wndHandle='101'/>");
        var request=Assert.IsType<CheckSimilarLaunch>(Assert.Single(decoded.Commands));
        Assert.Equal(new[]{7,8},request.PersonIds);Assert.Equal(2,request.PersonSearchMode);Assert.True(request.ReturnElectronicForm);
        var copy=JsonSerializer.Deserialize<LegacyLaunchRequest>(JsonSerializer.Serialize(decoded))!;copy.Validate();
        Assert.Equal(request,Assert.IsType<CheckSimilarLaunch>(Assert.Single(copy.Commands)) with{PersonIds=request.PersonIds});
        LegacyLaunchCommand old=new CheckSimilarLaunch(4,"raw",null,0,new(101,"","",""));
        var serialized=JsonSerializer.Deserialize<LegacyLaunchCommand>(JsonSerializer.Serialize(old))!;serialized.Validate();
        Assert.Empty(Assert.IsType<CheckSimilarLaunch>(serialized).PersonIds);
    }
    [Theory]
    [InlineData("-1")][InlineData("3")][InlineData("bad")]
    public void InvalidSimilarityModeRefusesBeforeIO(string mode)=>Assert.Throws<LegacyLaunchException>(()=>LegacyLaunchDecoder.Decode($"<checksimilar type='4' number='raw' usepersonids='{mode}' wndHandle='101'/>") );
    [Fact]
    public async Task ElectronicFormAndOffPageSelectionsCannotReturnPositiveIdentity()
    {
        int calls=0;
        await using var model=new LegacyLaunchChoiceViewModel((_,_)=>Task.FromResult(new LegacyLaunchChoicePage([Candidate(1,true),Candidate(2)],false)),(_,_)=>{calls++;return Task.FromResult(true);},true,false);
        await model.LoadAsync(0);model.Select(999);Assert.Null(await model.AcceptAsync());model.Select(1);Assert.False(model.CanAccept);Assert.Null(await model.AcceptAsync());
        model.Select(2);Assert.Equal(2,await model.AcceptAsync());Assert.Equal(1,calls);
    }
    [Fact]
    public async Task RevokedMembershipDoesNotReturnIdentity()
    {
        await using var model=new LegacyLaunchChoiceViewModel((_,_)=>Task.FromResult(new LegacyLaunchChoicePage([Candidate()],false)),(_,_)=>Task.FromResult(false),false,true);
        await model.LoadAsync(0);model.Select(1);Assert.Null(await model.AcceptAsync());
    }
    [Fact]
    public async Task NoncooperativeOldPageCannotReplaceNewPage()
    {
        var release=new TaskCompletionSource<LegacyLaunchChoicePage>(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var model=new LegacyLaunchChoiceViewModel((offset,_)=>offset==0?release.Task:Task.FromResult(new LegacyLaunchChoicePage([Candidate(2)],false)),(_,_)=>Task.FromResult(true),false,true);
        var old=model.LoadAsync(0);var next=model.LoadAsync(100);release.SetResult(new([Candidate()],true));await Task.WhenAll(old,next);
        Assert.Equal(2,Assert.Single(model.Items).DocumentId);Assert.Equal(100,model.Offset);
    }
    [Fact]
    public async Task NewPageInvalidatesAlreadyPendingPositiveAcceptance()
    {
        var release=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var model=new LegacyLaunchChoiceViewModel((offset,_)=>Task.FromResult(new LegacyLaunchChoicePage([Candidate(offset+1)],false)),(_,_)=>release.Task,false,true);
        await model.LoadAsync(0);model.Select(1);var answer=model.AcceptAsync();await model.LoadAsync(100);release.SetResult(true);
        Assert.Null(await answer);Assert.Null(model.SelectedId);
    }
    [Theory]
    [InlineData(SimilarDocumentMode.PersonsAndDate,0)] [InlineData(SimilarDocumentMode.Date,1)] [InlineData(SimilarDocumentMode.TypeDefault,-1)]
    public async Task LaunchUsesExactOriginalSimilarRPCWithoutPropertyEditorOrigin(SimilarDocumentMode mode,int condition)
    {
        var executor=new Procedure();var reader=new SqlLegacySimilarLaunchReader(executor);
        await reader.ReadAsync(new(4,"raw_%",new(2026,10,9),0,new(101,"","",""),[7,8]),mode,true,default);
        Assert.Equal("sp_ПохожиеДокументы",executor.Name);Assert.Equal("Launch.CheckSimilar",executor.Operation);Assert.Equal(4096,executor.Maximum);
        Assert.Equal("raw_%",executor.Parameters.Single(x=>x.Name=="@НомерДокумента").Value);
        Assert.Equal("7,8",executor.Parameters.Single(x=>x.Name=="@КодыЛиц").Value);
        var parameter=executor.Parameters.SingleOrDefault(x=>x.Name=="@УсловиеПохожести");
        if(condition<0)Assert.Null(parameter);else{Assert.NotNull(parameter);Assert.Equal(SqlDbType.TinyInt,parameter.Type);Assert.Equal((byte)condition,parameter.Value);}
    }
    private sealed class Procedure:IBoundedProcedureQueryExecutor
    {
        internal string Name="",Operation="";internal int Maximum;internal ImmutableArray<DatabaseProcedureParameter> Parameters;
        public Task<IReadOnlyList<T>> QueryAsync<T>(string operation,string sql,object? parameters,CancellationToken token,CommandType type=CommandType.Text)=>throw new InvalidOperationException("Only original read RPC is allowed.");
        public Task<IReadOnlyList<T>> ReadProcedureAsync<T>(string operation,string procedure,ImmutableArray<DatabaseProcedureParameter> parameters,int maximumRows,CancellationToken token)
        {Name=procedure;Operation=operation;Maximum=maximumRows;Parameters=parameters;return Task.FromResult<IReadOnlyList<T>>([]);}
    }
}
