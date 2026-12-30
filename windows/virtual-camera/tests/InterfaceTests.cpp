#include "pch.h"
#include "Pictures.h"
#include "PipeServer.h"
#include "Session.h"
#include "Test.h"

// The rules of COM and Media Foundation that Windows and other programs rely on

namespace
{
    // Two interfaces belong to the same object if they lead to the same IUnknown
    wil::com_ptr<IUnknown> IdentityOf(IUnknown* object)
    {
        wil::com_ptr<IUnknown> identity;
        THROW_IF_FAILED(object->QueryInterface(IID_PPV_ARGS(&identity)));
        return identity;
    }

    template <typename Interface>
    void CheckHas(IUnknown* object)
    {
        CHECK(IdentityOf(wil::com_query<Interface>(object).get()) == IdentityOf(object));
    }
}

TEST(interfaces, ClassFactoryFollowsCom)
{
    wil::com_ptr<IClassFactory> factory;
    CHECK_RESULT(CLASS_E_CLASSNOTAVAILABLE, Library().GetClassObject(CLSID_WICImagingFactory, IID_PPV_ARGS(&factory)));
    CHECK_RESULT(E_POINTER, Library().GetClassObject(CameraClass, IID_IClassFactory, nullptr));
    CHECK_RESULT(E_NOINTERFACE, Library().GetClassObject(CameraClass, IID_IMFActivate, factory.put_void()));
    CHECK_RESULT(S_OK, Library().GetClassObject(CameraClass, IID_PPV_ARGS(&factory)));

    wil::com_ptr<IMFActivate> activator;
    CHECK_RESULT(E_POINTER, factory->CreateInstance(nullptr, IID_IMFActivate, nullptr));
    CHECK_RESULT(CLASS_E_NOAGGREGATION, factory->CreateInstance(factory.get(), IID_PPV_ARGS(&activator)));
    CHECK_RESULT(E_NOINTERFACE, factory->CreateInstance(nullptr, IID_IMFMediaSource, activator.put_void()));
    CHECK_RESULT(S_OK, factory->CreateInstance(nullptr, IID_PPV_ARGS(&activator)));
    CheckHas<IMFActivate>(activator.get());
    CheckHas<IMFAttributes>(activator.get());

    CHECK_RESULT(S_FALSE, Library().CanUnloadNow());
    activator.reset();
    THROW_IF_FAILED(factory->LockServer(TRUE));
    factory.reset();
    CHECK_RESULT(S_FALSE, Library().CanUnloadNow());
    THROW_IF_FAILED(Library().GetClassObject(CameraClass, IID_PPV_ARGS(&factory)));
    THROW_IF_FAILED(factory->LockServer(FALSE));
    factory.reset();
    CHECK_RESULT(S_OK, Library().CanUnloadNow());
}

TEST(interfaces, ActivatorKeepsItsSourceUntilItIsShutDown)
{
    const auto activator = CreateActivator(PipeServer::UniqueName());
    CHECK_RESULT(E_POINTER, activator->ActivateObject(IID_IMFMediaSource, nullptr));
    wil::com_ptr<IMFMediaSource> first;
    wil::com_ptr<IMFMediaSource> second;
    CHECK_RESULT(E_NOINTERFACE, activator->ActivateObject(IID_IMFActivate, first.put_void()));
    CHECK_RESULT(S_OK, activator->ActivateObject(IID_PPV_ARGS(&first)));
    CHECK_RESULT(S_OK, activator->ActivateObject(IID_PPV_ARGS(&second)));
    CHECK(first == second);

    // Shutting down goes through to the source, detaching does not
    CHECK_RESULT(S_OK, activator->ShutdownObject());
    CHECK_RESULT(MF_E_SHUTDOWN, first->Stop());
    CHECK_RESULT(S_OK, activator->ShutdownObject());
    CHECK_RESULT(S_OK, activator->ActivateObject(IID_PPV_ARGS(&second)));
    CHECK(first != second);
    CHECK_RESULT(S_OK, activator->DetachObject());
    CHECK_RESULT(S_OK, second->Stop());

    // A program may also shut the source down itself
    CHECK_RESULT(S_OK, activator->ActivateObject(IID_PPV_ARGS(&first)));
    CHECK_RESULT(S_OK, first->Shutdown());
    CHECK_RESULT(S_OK, activator->ActivateObject(IID_PPV_ARGS(&second)));
    CHECK_RESULT(S_OK, second->Stop());
    CHECK_RESULT(S_OK, second->Shutdown());
}

TEST(interfaces, SourcePassesOnTheAttributesOfTheActivator)
{
    constexpr GUID Key{ 0x5f8d322e, 0x0fe4, 0x43e4, { 0x9e, 0x50, 0xd8, 0x3e, 0xcd, 0x9f, 0xc2, 0xb8 } };
    const auto activator = CreateActivator(PipeServer::UniqueName());
    THROW_IF_FAILED(activator->SetUINT32(Key, 4711));
    wil::com_ptr<IMFMediaSourceEx> source;
    THROW_IF_FAILED(activator->ActivateObject(IID_PPV_ARGS(&source)));
    const auto shutdown = wil::scope_exit([&] { source->Shutdown(); });
    wil::com_ptr<IMFAttributes> attributes;
    CHECK_RESULT(S_OK, source->GetSourceAttributes(&attributes));
    UINT32 value = 0;
    CHECK_RESULT(S_OK, attributes->GetUINT32(Key, &value));
    CHECK_EQUAL(4711u, value);
}

TEST(interfaces, SourceHasEverythingTheCameraServiceNeeds)
{
    const Session session(PipeServer::UniqueName());
    CheckHas<IMFMediaSourceEx>(session.source.get());
    CheckHas<IMFMediaSource>(session.source.get());
    CheckHas<IMFMediaEventGenerator>(session.source.get());
    CheckHas<IMFGetService>(session.source.get());
    CheckHas<IKsControl>(session.source.get());
    CheckHas<IMFSampleAllocatorControl>(session.source.get());

    DWORD characteristics = 0;
    CHECK_RESULT(S_OK, session.source->GetCharacteristics(&characteristics));
    CHECK_EQUAL(DWORD{ MFMEDIASOURCE_IS_LIVE }, characteristics);

    wil::com_ptr<IMFAttributes> attributes;
    CHECK_RESULT(MF_E_INVALIDSTREAMNUMBER, session.source->GetStreamAttributes(1, &attributes));
    CHECK_RESULT(S_OK, session.source->GetStreamAttributes(0, &attributes));
    wil::com_ptr<IMFStreamDescriptor> descriptor;
    BOOL isSelected = FALSE;
    THROW_IF_FAILED(session.Choose(ExpectedFormats[0])->GetStreamDescriptorByIndex(0, &isSelected, &descriptor));
    CHECK_EQUAL(TRUE, isSelected);
    for (IMFAttributes* store : { attributes.get(), static_cast<IMFAttributes*>(descriptor.get()) })
    {
        GUID category{};
        CHECK_RESULT(S_OK, store->GetGUID(MF_DEVICESTREAM_STREAM_CATEGORY, &category));
        CHECK(category == PINNAME_VIDEO_CAPTURE);
        CHECK_EQUAL(0u, MFGetAttributeUINT32(store, MF_DEVICESTREAM_STREAM_ID, 99));
        CHECK_EQUAL(1u, MFGetAttributeUINT32(store, MF_DEVICESTREAM_FRAMESERVER_SHARED, 99));
        CHECK_EQUAL(UINT32{ MFFrameSourceTypes_Color },
            MFGetAttributeUINT32(store, MF_DEVICESTREAM_ATTRIBUTE_FRAMESOURCE_TYPES, 99));
    }
}

TEST(interfaces, SourceSaysNoToWhatItCannotDo)
{
    const Session session(PipeServer::UniqueName());
    CHECK_RESULT(MF_E_INVALID_STATE_TRANSITION, session.source->Pause());
    CHECK_RESULT(E_NOTIMPL, session.source->SetD3DManager(nullptr));
    wil::com_ptr<IUnknown> object;
    CHECK_RESULT(MF_E_UNSUPPORTED_SERVICE, session.source.query<IMFGetService>()->GetService(MF_RATE_CONTROL_SERVICE, IID_PPV_ARGS(&object)));
    CHECK_RESULT(E_POINTER, session.source.query<IMFGetService>()->GetService(MF_RATE_CONTROL_SERVICE, IID_IUnknown, nullptr));

    const auto control = session.source.query<IKsControl>();
    KSPROPERTY property{ { { PROPSETID_VIDCAP_CAMERACONTROL, KSPROPERTY_CAMERACONTROL_ZOOM, KSPROPERTY_TYPE_GET } } };
    ULONG size = 0;
    const HRESULT unknown = HRESULT_FROM_WIN32(ERROR_SET_NOT_FOUND);
    CHECK_RESULT(unknown, control->KsProperty(&property, sizeof(property), nullptr, 0, &size));
    CHECK_RESULT(unknown, control->KsMethod(nullptr, 0, nullptr, 0, &size));
    CHECK_RESULT(unknown, control->KsEvent(nullptr, 0, nullptr, 0, &size));

    CHECK_RESULT(E_POINTER, session.source->CreatePresentationDescriptor(nullptr));
    CHECK_RESULT(E_POINTER, session.source->GetCharacteristics(nullptr));
    CHECK_RESULT(E_POINTER, session.source->GetSourceAttributes(nullptr));
    CHECK_RESULT(E_POINTER, session.source->GetStreamAttributes(0, nullptr));
}

TEST(interfaces, StartChecksWhatItGets)
{
    Session session(PipeServer::UniqueName());
    const PROPVARIANT now{};
    const auto good = session.Choose(ExpectedFormats[0]);
    CHECK_RESULT(E_POINTER, session.source->Start(nullptr, nullptr, &now));
    CHECK_RESULT(E_POINTER, session.source->Start(good.get(), nullptr, nullptr));
    CHECK_RESULT(MF_E_UNSUPPORTED_TIME_FORMAT, session.source->Start(good.get(), &MF_TIME_FORMAT_ENTRY_RELATIVE, &now));

    // A stream and a format of somebody else
    wil::com_ptr<IMFMediaType> type;
    THROW_IF_FAILED(MFCreateMediaType(&type));
    THROW_IF_FAILED(type->SetGUID(MF_MT_MAJOR_TYPE, MFMediaType_Video));
    THROW_IF_FAILED(type->SetGUID(MF_MT_SUBTYPE, MFVideoFormat_NV12));
    THROW_IF_FAILED(MFSetAttributeSize(type.get(), MF_MT_FRAME_SIZE, 100'000, 100'000));
    THROW_IF_FAILED(MFSetAttributeRatio(type.get(), MF_MT_FRAME_RATE, 30, 1));
    for (const auto& [id, expected] : { std::pair{ 0, MF_E_INVALIDMEDIATYPE }, std::pair{ 1, MF_E_INVALIDSTREAMNUMBER } })
    {
        IMFMediaType* types[] = { type.get() };
        wil::com_ptr<IMFStreamDescriptor> stream;
        THROW_IF_FAILED(MFCreateStreamDescriptor(id, 1, types, &stream));
        wil::com_ptr<IMFMediaTypeHandler> handler;
        THROW_IF_FAILED(stream->GetMediaTypeHandler(&handler));
        THROW_IF_FAILED(handler->SetCurrentMediaType(type.get()));
        IMFStreamDescriptor* streams[] = { stream.get() };
        wil::com_ptr<IMFPresentationDescriptor> bad;
        THROW_IF_FAILED(MFCreatePresentationDescriptor(1, streams, &bad));
        THROW_IF_FAILED(bad->SelectStream(0));
        CHECK_RESULT(expected, session.source->Start(bad.get(), nullptr, &now));
    }

    // None of this has any effect
    session.Start();
    THROW_IF_FAILED(session.stream->RequestSample(nullptr));
    CHECK(session.NextSample() != nullptr);
}

TEST(interfaces, EventsComeInOrder)
{
    FakeApp app;
    Session session(app.Name());
    session.Start(ExpectedFormats[0]);
    session.Start(ExpectedFormats[1]); // Another format while running
    CHECK_RESULT(S_OK, session.source->Stop());
    session.NextEvent(session.stream.get(), MEStreamStopped);
    session.NextEvent(session.source.get(), MESourceStopped);
    CHECK_RESULT(MF_E_INVALIDREQUEST, session.stream->RequestSample(nullptr));
    CHECK_RESULT(S_OK, session.source->Stop()); // Once more does no harm
    session.NextEvent(session.source.get(), MESourceStopped);

    session.stream.reset();
    session.Start(ExpectedFormats[2]);
    THROW_IF_FAILED(session.stream->RequestSample(nullptr));
    DWORD length = 0;
    THROW_IF_FAILED(session.NextSample()->GetTotalLength(&length));
    CHECK_EQUAL(ExpectedFormats[2].SampleSize(), length);

    // Without a selected stream
    const auto nothing = session.Choose(ExpectedFormats[0]);
    THROW_IF_FAILED(nothing->DeselectStream(0));
    const PROPVARIANT now{};
    CHECK_RESULT(S_OK, session.source->Start(nothing.get(), nullptr, &now));
    session.NextEvent(session.stream.get(), MEStreamStopped);
    session.NextEvent(session.source.get(), MESourceStarted);
}

TEST(interfaces, StreamKnowsItsState)
{
    Session session(PipeServer::UniqueName());
    session.Start();
    const auto& stream = session.stream;
    CheckHas<IMFMediaStream2>(stream.get());
    CheckHas<IMFMediaStream>(stream.get());
    CheckHas<IMFMediaEventGenerator>(stream.get());

    const auto checkState = [&](MF_STREAM_STATE expected) {
        MF_STREAM_STATE state{};
        CHECK_RESULT(S_OK, stream->GetStreamState(&state));
        CHECK_EQUAL(static_cast<int>(expected), static_cast<int>(state));
    };
    checkState(MF_STREAM_STATE_RUNNING);
    CHECK_RESULT(S_OK, stream->SetStreamState(MF_STREAM_STATE_PAUSED));
    checkState(MF_STREAM_STATE_PAUSED);
    CHECK_RESULT(MF_E_INVALIDREQUEST, stream->RequestSample(nullptr));
    CHECK_RESULT(S_OK, stream->SetStreamState(MF_STREAM_STATE_RUNNING));
    checkState(MF_STREAM_STATE_RUNNING);
    CHECK_RESULT(S_OK, stream->RequestSample(nullptr));
    CHECK(session.NextSample() != nullptr);

    CHECK_RESULT(S_OK, stream->SetStreamState(MF_STREAM_STATE_STOPPED));
    checkState(MF_STREAM_STATE_STOPPED);
    CHECK_RESULT(MF_E_INVALID_STATE_TRANSITION, stream->SetStreamState(MF_STREAM_STATE_PAUSED));
    CHECK_RESULT(MF_E_INVALIDREQUEST, stream->RequestSample(nullptr));
    CHECK_RESULT(S_OK, stream->SetStreamState(MF_STREAM_STATE_RUNNING));
    CHECK_RESULT(S_OK, stream->RequestSample(nullptr));
    CHECK(session.NextSample() != nullptr);
    CHECK_RESULT(MF_E_INVALID_STATE_TRANSITION, stream->SetStreamState(static_cast<MF_STREAM_STATE>(7)));
    CHECK_RESULT(E_POINTER, stream->GetStreamState(nullptr));

    wil::com_ptr<IMFMediaSource> source;
    CHECK_RESULT(S_OK, stream->GetMediaSource(&source));
    CHECK(IdentityOf(source.get()) == IdentityOf(session.source.get()));
}

TEST(interfaces, UsesTheAllocatorItGets)
{
    Session session(PipeServer::UniqueName());
    const auto control = session.source.query<IMFSampleAllocatorControl>();
    DWORD input = 99;
    MFSampleAllocatorUsage usage{};
    CHECK_RESULT(S_OK, control->GetAllocatorUsage(0, &input, &usage));
    CHECK_EQUAL(0u, input);
    CHECK_EQUAL(int{ MFSampleAllocatorUsage_UsesProvidedAllocator }, static_cast<int>(usage));
    CHECK_RESULT(MF_E_INVALIDSTREAMNUMBER, control->GetAllocatorUsage(1, &input, &usage));

    wil::com_ptr<IMFVideoSampleAllocatorEx> allocator;
    THROW_IF_FAILED(MFCreateVideoSampleAllocatorEx(IID_PPV_ARGS(&allocator)));
    CHECK_RESULT(MF_E_INVALIDSTREAMNUMBER, control->SetDefaultAllocator(1, allocator.get()));
    CHECK_RESULT(E_POINTER, control->SetDefaultAllocator(0, nullptr));
    CHECK_RESULT(E_NOINTERFACE, control->SetDefaultAllocator(0, control.get()));
    CHECK_RESULT(S_OK, control->SetDefaultAllocator(0, allocator.get()));

    for (int i = 0; i < 3; ++i)
    {
        // Whether the source uses this allocator shows in who has set it up
        wil::com_ptr<IMFSample> sample;
        CHECK_RESULT(MF_E_NOT_INITIALIZED, allocator->AllocateSample(&sample));
        session.stream.reset();
        session.Start(ExpectedFormats[i]);
        CHECK_RESULT(S_OK, allocator->AllocateSample(&sample));
        DWORD length = 0;
        THROW_IF_FAILED(sample->GetTotalLength(&length));
        CHECK_RESULT(MF_E_INVALIDREQUEST, control->SetDefaultAllocator(0, allocator.get()));
        THROW_IF_FAILED(session.stream->RequestSample(nullptr));
        CHECK(session.NextSample() != nullptr);
        sample.reset();
        THROW_IF_FAILED(session.source->Stop());
        session.NextEvent(session.stream.get(), MEStreamStopped);
        session.NextEvent(session.source.get(), MESourceStopped);
    }
}

// A program that holds on to all samples gets none until it lets go of one, and then everything goes on
TEST(interfaces, SurvivesAProgramThatKeepsAllSamples)
{
    Session session(PipeServer::UniqueName());
    session.Start();
    std::vector<wil::com_ptr<IMFSample>> samples;
    for (int i = 0; i < 12; ++i)
    {
        THROW_IF_FAILED(session.stream->RequestSample(nullptr));
    }
    for (int i = 0; i < 10; ++i)
    {
        samples.push_back(session.NextSample());
    }
    std::this_thread::sleep_for(std::chrono::milliseconds(100));
    wil::com_ptr<IMFMediaEvent> event;
    CHECK_RESULT(MF_E_NO_EVENTS_AVAILABLE, session.stream->GetEvent(MF_EVENT_FLAG_NO_WAIT, &event));
    samples.clear();
    CHECK(session.NextSample() != nullptr);
    CHECK(session.NextSample() != nullptr);
}

TEST(interfaces, NothingWorksAfterTheShutdown)
{
    Session session(PipeServer::UniqueName());
    const auto presentation = session.Choose(ExpectedFormats[0]);
    session.Start();
    const auto& [source, stream] = session;
    CHECK_RESULT(S_OK, source->Shutdown());
    CHECK_RESULT(S_OK, source->Shutdown());

    const PROPVARIANT now{};
    DWORD number = 0;
    MF_STREAM_STATE state{};
    MFSampleAllocatorUsage usage{};
    wil::com_ptr<IMFMediaEvent> event;
    wil::com_ptr<IMFPresentationDescriptor> descriptor;
    wil::com_ptr<IMFStreamDescriptor> streamDescriptor;
    wil::com_ptr<IMFAttributes> attributes;
    wil::com_ptr<IMFMediaSource> owner;
    CHECK_RESULT(MF_E_SHUTDOWN, source->Start(presentation.get(), nullptr, &now));
    CHECK_RESULT(MF_E_SHUTDOWN, source->Stop());
    CHECK_RESULT(MF_E_SHUTDOWN, source->Pause());
    CHECK_RESULT(MF_E_SHUTDOWN, source->GetEvent(0, &event));
    CHECK_RESULT(MF_E_SHUTDOWN, source->QueueEvent(MEError, GUID_NULL, S_OK, nullptr));
    CHECK_RESULT(MF_E_SHUTDOWN, source->GetCharacteristics(&number));
    CHECK_RESULT(MF_E_SHUTDOWN, source->CreatePresentationDescriptor(&descriptor));
    CHECK_RESULT(MF_E_SHUTDOWN, source->GetSourceAttributes(&attributes));
    CHECK_RESULT(MF_E_SHUTDOWN, source->GetStreamAttributes(0, &attributes));
    CHECK_RESULT(MF_E_SHUTDOWN, source.query<IMFSampleAllocatorControl>()->GetAllocatorUsage(0, &number, &usage));
    CHECK_RESULT(MF_E_SHUTDOWN, source.query<IMFSampleAllocatorControl>()->SetDefaultAllocator(0, source.get()));
    CHECK_RESULT(MF_E_SHUTDOWN, stream->GetEvent(0, &event));
    CHECK_RESULT(MF_E_SHUTDOWN, stream->QueueEvent(MEError, GUID_NULL, S_OK, nullptr));
    CHECK_RESULT(MF_E_SHUTDOWN, stream->GetMediaSource(&owner));
    CHECK_RESULT(MF_E_SHUTDOWN, stream->GetStreamDescriptor(&streamDescriptor));
    CHECK_RESULT(MF_E_SHUTDOWN, stream->RequestSample(nullptr));
    CHECK_RESULT(MF_E_SHUTDOWN, stream->SetStreamState(MF_STREAM_STATE_RUNNING));
    CHECK_RESULT(MF_E_SHUTDOWN, stream->GetStreamState(&state));
}

// Programs also forget the shutdown, or keep the stream longer than the source
TEST(interfaces, SurvivesAProgramThatForgetsTheShutdown)
{
    wil::com_ptr<IMFMediaStream2> stream;
    {
        wil::com_ptr<IMFMediaSource> source;
        THROW_IF_FAILED(CreateActivator(PipeServer::UniqueName())->ActivateObject(IID_PPV_ARGS(&source)));
        wil::com_ptr<IMFPresentationDescriptor> presentation;
        THROW_IF_FAILED(source->CreatePresentationDescriptor(&presentation));
        const PROPVARIANT now{};
        THROW_IF_FAILED(source->Start(presentation.get(), nullptr, &now));
        wil::com_ptr<IMFMediaEvent> event;
        THROW_IF_FAILED(source->GetEvent(0, &event));
        wil::unique_prop_variant value;
        THROW_IF_FAILED(event->GetValue(&value));
        stream = wil::com_query<IMFMediaStream2>(value.punkVal);
        THROW_IF_FAILED(stream->RequestSample(nullptr));
    }
    wil::com_ptr<IMFMediaSource> source;
    CHECK_RESULT(MF_E_SHUTDOWN, stream->GetMediaSource(&source));
    CHECK_RESULT(MF_E_SHUTDOWN, stream->RequestSample(nullptr));
}
