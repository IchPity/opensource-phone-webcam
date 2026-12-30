#include "pch.h"
#include "Session.h"
#include "Test.h"

Session::Session(const std::wstring& pipe)
{
    THROW_IF_FAILED(CreateActivator(pipe)->ActivateObject(IID_PPV_ARGS(&source)));
}

Session::~Session()
{
    source->Shutdown();
}

wil::com_ptr<IMFPresentationDescriptor> Session::Choose(const Format& format) const
{
    wil::com_ptr<IMFPresentationDescriptor> presentation;
    THROW_IF_FAILED(source->CreatePresentationDescriptor(&presentation));
    BOOL isSelected = FALSE;
    wil::com_ptr<IMFStreamDescriptor> descriptor;
    THROW_IF_FAILED(presentation->GetStreamDescriptorByIndex(0, &isSelected, &descriptor));
    wil::com_ptr<IMFMediaTypeHandler> types;
    THROW_IF_FAILED(descriptor->GetMediaTypeHandler(&types));
    wil::com_ptr<IMFMediaType> type;
    const auto place = std::ranges::find(ExpectedFormats, format) - ExpectedFormats.begin();
    THROW_IF_FAILED(types->GetMediaTypeByIndex(static_cast<DWORD>(place), &type));
    THROW_IF_FAILED(types->SetCurrentMediaType(type.get()));
    return presentation;
}

void Session::Start(const Format& format)
{
    const PROPVARIANT now{};
    THROW_IF_FAILED(source->Start(Choose(format).get(), nullptr, &now));
    const auto value = NextEvent(source.get(), stream ? MEUpdatedStream : MENewStream);
    stream = wil::com_query<IMFMediaStream2>(value.punkVal);
    NextEvent(source.get(), MESourceStarted);
    NextEvent(stream.get(), MEStreamStarted);
}

wil::unique_prop_variant Session::NextEvent(IMFMediaEventGenerator* generator, MediaEventType type) const
{
    wil::com_ptr<IMFMediaEvent> event;
    THROW_IF_FAILED(generator->GetEvent(MF_EVENT_FLAG_NO_WAIT, &event));
    MediaEventType actual = MEUnknown;
    THROW_IF_FAILED(event->GetType(&actual));
    CHECK_EQUAL(static_cast<int>(type), static_cast<int>(actual));
    HRESULT status = S_OK;
    THROW_IF_FAILED(event->GetStatus(&status));
    CHECK_RESULT(S_OK, status);
    wil::unique_prop_variant value;
    THROW_IF_FAILED(event->GetValue(&value));
    return value;
}

wil::com_ptr<IMFSample> Session::NextSample() const
{
    for (;;)
    {
        wil::com_ptr<IMFMediaEvent> event;
        THROW_IF_FAILED(stream->GetEvent(0, &event));
        MediaEventType type = MEUnknown;
        THROW_IF_FAILED(event->GetType(&type));
        if (type == MEMediaSample)
        {
            wil::unique_prop_variant value;
            THROW_IF_FAILED(event->GetValue(&value));
            return wil::com_query<IMFSample>(value.punkVal);
        }
    }
}
