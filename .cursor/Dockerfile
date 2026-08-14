FROM mcr.microsoft.com/dotnet/sdk:10.0-bookworm-slim

RUN apt-get update \
    && apt-get install -y --no-install-recommends git \
    && rm -rf /var/lib/apt/lists/*
