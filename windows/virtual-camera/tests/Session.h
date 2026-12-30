#pragma once

#include "Camera.h"

// Uses the camera directly through its COM interfaces, without the source reader, to test every single call
struct Session
{
    explicit Session(const std::wstring& pipe);
    ~Session();

    // What a program passes to IMFMediaSource::Start to get this format
    wil::com_ptr<IMFPresentationDescriptor> Choose(const Format& format) const;
    void Start(const Format& format = ExpectedFormats.front());

    // The next event, which must have this type
    wil::unique_prop_variant NextEvent(IMFMediaEventGenerator* generator, MediaEventType type) const;

    // The answer to the last request. Skips all other events.
    wil::com_ptr<IMFSample> NextSample() const;

    wil::com_ptr<IMFMediaSourceEx> source;
    wil::com_ptr<IMFMediaStream2> stream; // From the event MENewStream, so there is none before the first start
};
