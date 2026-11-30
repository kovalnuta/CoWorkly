#include <windows.h>
#include <winternl.h>
#include <cstdio>
#include <string>
#include <map>
#include <vector>

struct Hook { const char* name; uintptr_t address; };
template<class T> bool read(HANDLE process, uintptr_t location, T& value) {
    return ReadProcessMemory(process, reinterpret_cast<void*>(location), &value, sizeof(value), nullptr);
}
int wmain(int argc, wchar_t** argv) {
    if (argc != 5) return 64;
    std::wstring command = L"\"" + std::wstring(argv[1]) + L"\" --lab03 " + argv[2];
    SECURITY_ATTRIBUTES sa{sizeof(sa), nullptr, TRUE};
    HANDLE out = CreateFileW(argv[3], GENERIC_WRITE, FILE_SHARE_READ, &sa, CREATE_ALWAYS, 0, nullptr);
    HANDLE in = CreateFileW(L"NUL", GENERIC_READ, FILE_SHARE_READ|FILE_SHARE_WRITE, &sa, OPEN_EXISTING, 0, nullptr);
    FILE* trace=nullptr;
    if (_wfopen_s(&trace, argv[4], L"w, ccs=UTF-8") || out==INVALID_HANDLE_VALUE || in==INVALID_HANDLE_VALUE) return 65;
    STARTUPINFOW si{sizeof(si)};
    si.dwFlags=STARTF_USESTDHANDLES;
    si.hStdOutput=si.hStdError=out;
    si.hStdInput=in;
    PROCESS_INFORMATION process{};
    if (!CreateProcessW(argv[1], command.data(), nullptr,nullptr,TRUE,DEBUG_ONLY_THIS_PROCESS|CREATE_NO_WINDOW,nullptr,nullptr,&si,&process)) {
        fwprintf(trace,L"CreateProcess error=%lu\n",GetLastError()); return 66;
    }
    CloseHandle(out); CloseHandle(in);
    CloseHandle(process.hThread);
    DebugSetProcessKillOnExit(TRUE);
    auto ntdll=GetModuleHandleW(L"ntdll.dll");
    std::map<uintptr_t,const char*> hooks;
    uintptr_t remoteBase=0;
    bool armed=false;
    DWORD result=67;
    for (;;) {
        DEBUG_EVENT event{};
        if (!WaitForDebugEvent(&event, 15000)) break;
        DWORD next=DBG_CONTINUE;
        if(event.dwDebugEventCode==CREATE_PROCESS_DEBUG_EVENT && event.u.CreateProcessInfo.hFile)
            CloseHandle(event.u.CreateProcessInfo.hFile);
        if(event.dwDebugEventCode==LOAD_DLL_DEBUG_EVENT && event.u.LoadDll.hFile) {
            wchar_t path[2048]{};
            if(GetFinalPathNameByHandleW(event.u.LoadDll.hFile,path,2048,0)) {
                const wchar_t* base=wcsrchr(path,L'\\');
                if(base && !_wcsicmp(base+1,L"ntdll.dll")) remoteBase=(uintptr_t)event.u.LoadDll.lpBaseOfDll;
            }
            CloseHandle(event.u.LoadDll.hFile);
        }
        if(event.dwDebugEventCode==EXIT_PROCESS_DEBUG_EVENT) result=event.u.ExitProcess.dwExitCode;
        if(event.dwDebugEventCode==EXCEPTION_DEBUG_EVENT) {
            auto ex=event.u.Exception.ExceptionRecord;
            auto address=(uintptr_t)ex.ExceptionAddress;
            auto it=hooks.find(address);
            if(ex.ExceptionCode==EXCEPTION_BREAKPOINT && it!=hooks.end()) {
                HANDLE thread=OpenThread(THREAD_GET_CONTEXT|THREAD_SET_CONTEXT,FALSE,event.dwThreadId);
                CONTEXT ctx{}; ctx.ContextFlags=CONTEXT_FULL;
                if(!thread || !GetThreadContext(thread,&ctx)) break;
                std::wstring name;
                std::string operation=it->second;
                if(operation=="NtCreateFile" || operation=="NtCreateNamedPipeFile" || operation=="NtOpenFile") {
                    OBJECT_ATTRIBUTES attrs{}; UNICODE_STRING text{};
                    if(read(process.hProcess,ctx.R8,attrs) && read(process.hProcess,(uintptr_t)attrs.ObjectName,text) && text.Length<4000) {
                        name.resize(text.Length/sizeof(wchar_t));
                        ReadProcessMemory(process.hProcess,text.Buffer,name.data(),text.Length,nullptr);
                    }
                }
                ULONG bytes=0;
                if(operation=="NtReadFile" || operation=="NtWriteFile") read(process.hProcess,ctx.Rsp+0x38,bytes);
                fwprintf(trace,L"%llu pid=%lu tid=%lu %hs rcx=0x%llX bytes=%lu %ls\n",GetTickCount64(),event.dwProcessId,event.dwThreadId,it->second,ctx.Rcx,bytes,name.c_str());
                ctx.R10=ctx.Rcx; ctx.Rip=address+3;
                if(!SetThreadContext(thread,&ctx)) break;
                CloseHandle(thread);
            } else if(ex.ExceptionCode==EXCEPTION_BREAKPOINT && !armed && remoteBase) {
                armed=true;
                for(const char* name:{"NtCreateNamedPipeFile","NtCreateFile","NtOpenFile","NtReadFile","NtWriteFile","NtClose","NtSetInformationFile"}) {
                    auto address=remoteBase+(uintptr_t)GetProcAddress(ntdll,name)-(uintptr_t)ntdll;
                    unsigned char prefix[3]{};
                    if(!ReadProcessMemory(process.hProcess,(void*)address,prefix,3,nullptr) ||
                        prefix[0]!=0x4c || prefix[1]!=0x8b || prefix[2]!=0xd1) continue;
                    unsigned char breakpoint=0xcc;
                    if(WriteProcessMemory(process.hProcess,(void*)address,&breakpoint,1,nullptr)) {
                        FlushInstructionCache(process.hProcess,(void*)address,1);
                        hooks.emplace(address,name);
                    }
                }
                fwprintf(trace,L"TRACE pid=%lu hooks=%zu\n",event.dwProcessId,hooks.size());
            } else next=DBG_EXCEPTION_NOT_HANDLED;
        }
        ContinueDebugEvent(event.dwProcessId,event.dwThreadId,next);
        if(event.dwDebugEventCode==EXIT_PROCESS_DEBUG_EVENT) break;
    }
    fwprintf(trace,L"EXIT code=%lu\n",result);
    fclose(trace);
    CloseHandle(process.hProcess);
    return result;
}
