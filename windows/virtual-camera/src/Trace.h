#pragma once

// Events that show what happens inside the camera service. README.md describes how to record them.
TRACELOGGING_DECLARE_PROVIDER(TraceProvider);

#define TRACE(name, ...) TraceLoggingWrite(TraceProvider, name, __VA_ARGS__)

void StartTracing();
void StopTracing();
