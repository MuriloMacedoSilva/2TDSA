using Moq;
using TaskApi.Models;
using TaskApi.Services;
using TaskApi.Repositories;
using Xunit;

namespace TaskApi.UnitTests;

public class TaskServiceTests
{
    private readonly Mock<ITaskRepository> _repositoryMock;
    private readonly ITaskService _service;

    public TaskServiceTests()
    {
        _repositoryMock = new Mock<ITaskRepository>();
        _service = new TaskService(_repositoryMock.Object);
    }

    [Fact]
    public void Create_ComTituloValido_DeveChamarRepositorioEDevolverTarefa()
    {
        //ARRANGE
        var dto = new CreateTaskDto("Comprar café");
        _repositoryMock
            .Setup(r => r.Add(It.IsAny<TaskItem>()))
            .Returns((TaskItem t) => t);
        
        //ACT
        var result = _service.Create(dto);
        
        //ASSERT
        Assert.Equal("Comprar café", result.Title);
        Assert.False(result.IsDone);
        
        _repositoryMock.Verify(r => r.Add(
            It.Is<TaskItem>( t => t.Title == "Comprar café")), Times.Once);
    }
}