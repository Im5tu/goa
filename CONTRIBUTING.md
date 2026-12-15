# Contributing to Goa

Thank you for your interest in contributing to Goa! We welcome contributions from the community.

## Code of Conduct

This project adheres to the [Contributor Covenant Code of Conduct](CODE_OF_CONDUCT.md). By participating, you are expected to uphold this code.

## Getting Started

1. Fork the repository
2. Clone your fork locally
3. Create a new branch for your feature or bugfix
4. Make your changes following the project conventions
5. Test your changes
6. Submit a pull request

## Development Setup

```bash
# Clone your fork
git clone https://github.com/YOUR-USERNAME/goa.git
cd goa

# Build the solution
dotnet build

# Run tests
dotnet test
```

The SQS, SNS, EventBridge, S3 and DynamoDB integration tests run against one of two AWS backends, picked by the
`GOA_TEST_BACKEND` environment variable:

| `GOA_TEST_BACKEND` | Backend | Needs |
|---|---|---|
| `inmemoryaws` (default) | [InMemoryAws](https://github.com/justeattakeaway/InMemoryAws), in process. The Lambda tests are skipped, as it doesn't emulate Lambda. | Nothing |
| `floci` | [Floci](https://github.com/floci-io/floci), in a container per test assembly, with SigV4 signature verification on for every service. Runs the Lambda tests too. | Docker |

```bash
dotnet test                              # InMemoryAws
GOA_TEST_BACKEND=floci dotnet test       # Floci
```

CI runs the suite against both. With Floci you can also point the tests at an instance that is already running
instead of starting one per test assembly, and pick another image:

```bash
docker run -d -p 4566:4566 -v /var/run/docker.sock:/var/run/docker.sock \
  -e FLOCI_AUTH_VALIDATE_SIGNATURES=true -e FLOCI_DOCKER_RESOURCE_NAMESPACE=goa-tests floci/floci:2.7.0
GOA_TEST_BACKEND=floci GOA_TEST_FLOCI_ENDPOINT=http://localhost:4566 dotnet test
GOA_TEST_BACKEND=floci GOA_TEST_FLOCI_IMAGE=floci/floci:nightly dotnet test
```

Floci runs each Lambda function in a container of its own, so it needs the Docker socket for the Lambda tests. The
resource namespace keeps it from removing the Lambda containers of any other Floci on the same Docker host when it
starts. If only root can use the socket, add `-e FLOCI_RUN_AS_ROOT=true`
([Floci's Docker configuration](https://github.com/floci-io/floci/blob/main/docs/configuration/docker.md)). On a Floci
that is already running, each fixture deletes the resources it created when it is done. The first Lambda test run
pulls the function runtime image (`public.ecr.aws/lambda/python:3.12`), which makes its setup slower.

The benchmarks always run against Floci over HTTP, each in a container of its own (`GOA_TEST_FLOCI_ENDPOINT` doesn't
apply to them), so they need Docker.

## Project Conventions

### Code Style
- Follow existing code conventions and patterns in the codebase
- Use meaningful names for variables, methods, and classes
- Write XML documentation comments for public APIs
- Ensure code is compatible with Native AOT compilation

### Architecture
- Keep dependencies minimal and focused
- Maintain compatibility with .NET 9.0 and .NET 10.0
- Follow the existing patterns for AWS service clients
- Use source generators where appropriate for performance

### Testing
- Write unit tests for new functionality
- Write integration tests against `AwsTestBackend` (in `tests/Clients/Goa.Clients.Testing`), not a particular emulator, so they run on both backends: build the real Goa client with the backend's service URL and `ConnectGoaClient`, and set up resources with an AWS SDK client from `ConfigureSdk` (see any `*TestFixture` under `tests/Clients`)
- Ensure all tests pass before submitting PR

## Pull Request Guidelines

### Size and Scope
- **Keep PRs focused and small** - ideally under 100 files changed
- Submit one feature or fix per PR
- If you have a large change, consider breaking it into smaller PRs

### PR Requirements
- Include a clear description of what the PR does
- Reference any related issues
- Add tests for new functionality
- Update documentation as needed
- Ensure CI/CD pipeline passes

## Reporting Issues

When reporting issues, please include:

- Clear description of the problem
- Steps to reproduce
- Expected vs actual behavior
- Environment details (.NET version, OS, etc.)
- Code samples if applicable

## Questions?

If you have questions about contributing, please:

1. Check existing issues and discussions
2. Create a new issue with the "question" label
3. Join community discussions

Thank you for contributing to Goa!