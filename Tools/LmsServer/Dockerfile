# Multi-stage Dockerfile for Render (Python FastAPI + WebSocket + .NET 8 mospractice-cli)
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS cli-build
WORKDIR /src
COPY Core/ Core/
COPY Tools/GradeCli/ Tools/GradeCli/
RUN dotnet publish Tools/GradeCli/MosPractice.Cli.csproj -c Release -o /cli

FROM mcr.microsoft.com/dotnet/runtime:8.0 AS runtime
RUN apt-get update && apt-get install -y --no-install-recommends python3 python3-pip python3-venv \
    && rm -rf /var/lib/apt/lists/*

WORKDIR /app
COPY --from=cli-build /cli /app/cli
COPY Tools/LmsServer/requirements.txt /app/requirements.txt
RUN python3 -m venv /opt/venv && /opt/venv/bin/pip install --no-cache-dir -r /app/requirements.txt

COPY Tools/LmsServer/ /app/
ENV PATH="/opt/venv/bin:$PATH" \
    MOSPRACTICE_CLI="dotnet /app/cli/mospractice-cli.dll" \
    EXPRACTICE_CLI="dotnet /app/cli/mospractice-cli.dll" \
    LMS_DATA="/app/data" \
    PYTHONUNBUFFERED=1

EXPOSE 8000
CMD ["sh", "-c", "uvicorn server:app --host 0.0.0.0 --port ${PORT:-8000}"]
