using AgentConductor.Application.Requests;
using Microsoft.SemanticKernel;

namespace AgentConductor.Application.Interfaces;

public interface IKernelFactory
{
    Task<Kernel> CreateKernelAsync(KernelCreationRequest request);
}
