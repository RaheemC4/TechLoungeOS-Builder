// Desktop preview by default; explicit --pe enables the guarded installer handoff.
#ifndef UNICODE
#define UNICODE
#endif
#define _UNICODE
#define COBJMACROS
#include <windows.h>
#include <windowsx.h>
#include <shellapi.h>
#include <commctrl.h>
#include <shlobj.h>
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include "Ambient.h"
#include "InputEditing.h"
#include "Motion.h"
#include "PreviewSurface.h"
#include "Brand.h"
#include "FrameClock.h"
#include "SetupHandoff.h"
#include "ToolCatalog.h"

static uint32_t background[RW*RH];
static double page=0, target=0, hover[9]={0}, fieldHover[4]={0}, fieldFocus[4]={0}, typingPulse[4]={0}, checkPose[2]={1,0}, lastTime=0;
static double pageVelocity=0,hoverVelocity[9]={0},focusVelocity[4]={0},fieldVelocity[4]={0},checkVelocity[2]={0},pressPose[7]={0},pressVelocity[7]={0};
static int scalePercent=100;
static int scaleFor(int w,int h){
 // Preserve the compact 800 × 600 layout on low-resolution firmware.
 if(w<800||h<600)return max(1,min(w*100/800,h*100/600));
 return min(250,max(100,min(w/12,h/7)/25*25));
}
static int device(int length){return MulDiv(length,scalePercent,100);}
static int logical(int length){return MulDiv(length,100,scalePercent);}
static void mapLayout(HDC dc){
 SetMapMode(dc,MM_ANISOTROPIC);
 SetWindowExtEx(dc,100,100,NULL);SetViewportExtEx(dc,scalePercent,scalePercent,NULL);
}
static Surface paintSurface={0},transitionSurface={0};
static FrameClock frameClock={0};
static double backgroundFrame=-1;
static int backgroundContrast=-1;
static int startingSetup=0;
static int automaticSignin=1,helloAfterSetup=0;
static int keyboardFocus=0;
static int measureMode=0;
static int forcedLegacyClock=0;
static int hot=-1, pressed=-1, focus=-1, reduced=0, contrast=0, demo=0, forcedReduced=0, fontVerified=1;
static HFONT fonts[2][49];
static wchar_t fontPaths[2][MAX_PATH];
static wchar_t *metricsPath=NULL;
static unsigned paints=0;
static double paintTotal=0,paintMax=0,started=0;
static double paintSamples[8192],intervalSamples[8192],lastPaint=0;
static unsigned sampleCount=0,intervalCount=0;
static HWND inputs[4];
static HBRUSH editBrush=NULL;
static int liveControls=0;
static enum PasswordState { BLANK, UNCONFIRMED, INCOMPLETE, MISMATCH, MATCHED } passwordState=BLANK;
static int confirmationWrong(void){
 return passwordState==MISMATCH||(passwordState==INCOMPLETE&&GetFocus()!=inputs[3]);
}
static int passwordReady(void){
 return passwordState==MATCHED||(passwordState==BLANK&&!helloAfterSetup);
}
static int pendingFocus=-1;
static const wchar_t *formError=NULL;
static double confirmPose=0,confirmVelocity=0;
static RECT savedWorkArea;
static int workAreaChanged=0;
enum Panel {NONE,TOOLS,MORE,POWER,ABOUT,SHUT_CONFIRM,RESTART_CONFIRM};
static enum Panel panel=NONE,previousPanel=NONE;
static enum Panel shownPanel(void){return panel?panel:previousPanel;}
static int toolsPage=0;
static double panelSwap=1,swapVelocity=0,toolPress[15]={0},toolPressVelocity[15]={0};
static double dockLeft=8,dockWidth=184,leftVelocity=0,widthVelocity=0;
static double toolsPose=0,toolsVelocity=0,toolHover[15]={0},toolVelocity[15]={0};
static const COLORREF ink=RGB(239,237,248), muted=RGB(198,193,215), accent=RGB(202,180,255);
static double now(void){ LARGE_INTEGER n,f; QueryPerformanceCounter(&n);QueryPerformanceFrequency(&f);return (double)n.QuadPart/f.QuadPart; }
static COLORREF blend(COLORREF a,COLORREF b,double p){p=unit(p);return RGB((int)(GetRValue(a)+(GetRValue(b)-GetRValue(a))*p),(int)(GetGValue(a)+(GetGValue(b)-GetGValue(a))*p),(int)(GetBValue(a)+(GetBValue(b)-GetBValue(a))*p));}
static double follow(double value,double goal,double dt){return goal+(value-goal)*exp(-dt*20);}
static void rect(HDC dc,int x,int y,int w,int h,int radius,COLORREF fill,COLORREF edge){
 HBRUSH brush=CreateSolidBrush(fill);HPEN pen=CreatePen(PS_SOLID,1,edge);HGDIOBJ ob=SelectObject(dc,brush),op=SelectObject(dc,pen);
 RoundRect(dc,x,y,x+w,y+h,radius*2,radius*2);SelectObject(dc,op);SelectObject(dc,ob);DeleteObject(pen);DeleteObject(brush);
}
static void focusRing(HDC dc,RECT r,int radius,COLORREF colour){
 HPEN pen=CreatePen(PS_SOLID,2,colour);HGDIOBJ p=SelectObject(dc,pen),b=SelectObject(dc,GetStockObject(NULL_BRUSH));
 RoundRect(dc,r.left+3,r.top+3,r.right-3,r.bottom-3,radius*2,radius*2);SelectObject(dc,b);SelectObject(dc,p);DeleteObject(pen);
}
static HFONT setupFont(HDC dc,int size,int bold){
 if(size>48)size=48;
 if(fonts[bold][size])return fonts[bold][size];
 fonts[bold][size]=CreateFontW(-size,0,0,0,bold?600:400,0,0,0,DEFAULT_CHARSET,OUT_TT_ONLY_PRECIS,CLIP_DEFAULT_PRECIS,ANTIALIASED_QUALITY,DEFAULT_PITCH,L"Manrope");
 HGDIOBJ old=SelectObject(dc,fonts[bold][size]);
 wchar_t face[64]={0};if(!GetTextFaceW(dc,64,face)||wcscmp(face,L"Manrope"))fontVerified=0;
 SelectObject(dc,old);return fonts[bold][size];
}
static void alignedText(HDC dc,int x,int y,int w,int h,const wchar_t *s,int size,int bold,COLORREF colour,UINT alignment){
 HGDIOBJ old=SelectObject(dc,setupFont(dc,size,bold));
 SetBkMode(dc,TRANSPARENT);SetTextColor(dc,colour);RECT r={x,y,x+w,y+h};DrawTextW(dc,s,-1,&r,alignment|DT_NOPREFIX|DT_VCENTER|DT_SINGLELINE|DT_END_ELLIPSIS);SelectObject(dc,old);
}
static void text(HDC dc,int x,int y,int w,int h,const wchar_t *s,int size,int bold,COLORREF colour){
 alignedText(dc,x,y,w,h,s,size,bold,colour,DT_LEFT);
}
#include "SetupViews.h"
static void backdrop(HDC dc,int w,int h,double t){
 BITMAPINFO bmi={0};bmi.bmiHeader.biSize=sizeof(BITMAPINFOHEADER);bmi.bmiHeader.biWidth=RW;bmi.bmiHeader.biHeight=-RH;bmi.bmiHeader.biPlanes=1;bmi.bmiHeader.biBitCount=32;
 double frame=floor(t*30);
 if(contrast){RECT area=box(0,0,w,h);FillRect(dc,&area,GetSysColorBrush(COLOR_WINDOW));}else{
 if(frame!=backgroundFrame||contrast!=backgroundContrast){RenderFrame(background,t,contrast);backgroundFrame=frame;backgroundContrast=contrast;}
 SetStretchBltMode(dc,HALFTONE);StretchDIBits(dc,0,0,w+1,h+1,0,0,RW,RH,background,&bmi,DIB_RGB_COLORS,SRCCOPY);
 }
 if(!contrast)mark(dc,26,19,38,0);
 text(dc,75,18,270,39,L"TechLoungeOS",18,1,contrast?GetSysColor(COLOR_WINDOWTEXT):ink);
 if(peMode&&!startingSetup){
   int x=w-308;
   plate(dc,x,17,284,38,17,contrast?GetSysColor(COLOR_WINDOW):RGB(39,35,56),RGB(27,24,41),contrast?paper():RGB(81,74,107),6);
   text(dc,x+16,17,128,38,L"Return to setup",13,0,hint());
   text(dc,x+137,17,143,38,L"Ctrl + Alt + Home",13,1,tint());
 }
}
static void content(HDC dc,int w,int h,int isAccount,double t){
 COLORREF fg=contrast?GetSysColor(COLOR_WINDOWTEXT):ink,sub=contrast?fg:muted;
 if(isAccount){accountContent(dc,w,h,t);return;}
   int wide=w>=1050,x=(w-(wide?880:700))/2,y=h/2-127;
   int size=wide?250:186,cx=w-x-size/2-14,cy=h/2-14;
   double drift=reduced?0:.085+.048*sin(t*1.8);
   if(!contrast){
     for(int i=0;i<3;i++){
       int radius=size/2+22+i*24;
       COLORREF shade=blend(RGB(82,64,130),RGB(147,116,213),.28+.16*cos(t*1.8-i));
       HPEN pen=CreatePen(PS_SOLID,1,shade);HGDIOBJ old=SelectObject(dc,pen),brush=SelectObject(dc,GetStockObject(NULL_BRUSH));
       Ellipse(dc,cx-radius,cy-radius,cx+radius,cy+radius);
       SelectObject(dc,brush);SelectObject(dc,old);DeleteObject(pen);
       double angle=(i==1?-1:1)*t*(.35+.1*i)+2.1*i;
       int px=cx+(int)(cos(angle)*radius),py=cy+(int)(sin(angle)*radius);
       flat(dc,px-3,py-3,6,6,3,RGB(232,211,255),accent);
     }
     mark(dc,cx-size/2,cy-size/2+7,size,drift);
   }
   text(dc,x,y+6,440,28,L"WINDOWS SETUP",13,1,contrast?fg:accent);
   text(dc,x,y+42,wide?560:430,70,L"Set up Windows",wide?48:41,1,fg);
   text(dc,x,y+123,450,30,L"Create your local account, then choose",18,0,sub);
   text(dc,x,y+152,450,30,L"where to install Windows.",18,0,sub);
   text(dc,x,y+211,450,28,L"Select Install Windows below to begin.",14,1,contrast?fg:accent);
}
static void scene(HDC dc,int w,int h,double t){
 backdrop(dc,w,h,t);
 if(startingSetup){
   int cx=w/2,cy=h/2;
   COLORREF fg=contrast?GetSysColor(COLOR_WINDOWTEXT):ink;
   if(!contrast)mark(dc,cx-80,cy-108,160,reduced?0:.09+.06*sin(t*2.4));
   alignedText(dc,0,cy+64,w,46,L"Starting Windows Setup",26,1,fg,DT_CENTER);
   if(!reduced)for(int i=-2;i<=2;i++){
     double wave=.5+.5*cos(t*5-i*.9);
     int y=cy+135-(int)(wave*9);
     COLORREF light=blend(RGB(108,81,186),RGB(249,223,255),wave);
     flat(dc,cx+17*i-4,y,9,9,5,light,light);
   }
   return;
 }
 // One uninterrupted background and dock. Fade the outgoing labels out
 // before showing the next panel, even when the transition reverses.
 double open=unit(toolsPose);
 int auxiliary=open>.5;
 double phase=auxiliary?(open-.5)*2:(1-open*2)*unit(fabs(page-.5)*2);
 if(auxiliary)phase*=.72+.28*panelSwap;
 double opacity=phase*phase*(3-2*phase);
 int layered=opacity<.999&&ensureSurface(&transitionSurface,dc,device(w),device(h));
 HDC layer=layered?transitionSurface.dc:dc;
 if(layered){
   mapLayout(layer);
   BitBlt(layer,0,0,w,h,dc,0,0,SRCCOPY);
   SetViewportOrgEx(layer,0,device((int)round((1-phase)*27)),NULL);
 }
 if(auxiliary){
   if(shownPanel()==TOOLS)toolsContent(layer,w,h);else menuContent(layer,w,h);
 }else content(layer,w,h,page>.5,t);
 if(layered){
   SetViewportOrgEx(layer,0,0,NULL);
   BLENDFUNCTION mix={AC_SRC_OVER,0,(BYTE)round(opacity*255),0};
   AlphaBlend(dc,0,0,w,h,layer,0,0,w,h,mix);
 }
 toolbar(dc,w,h);
}
static void clearVelocities(void){
 confirmVelocity=leftVelocity=widthVelocity=swapVelocity=0;memset(toolPressVelocity,0,sizeof(toolPressVelocity));
 pageVelocity=0;toolsVelocity=0;memset(toolVelocity,0,sizeof(toolVelocity));memset(hoverVelocity,0,sizeof(hoverVelocity));memset(focusVelocity,0,sizeof(focusVelocity));memset(fieldVelocity,0,sizeof(fieldVelocity));memset(checkVelocity,0,sizeof(checkVelocity));memset(pressVelocity,0,sizeof(pressVelocity));
}
static void settings(void){BOOL enabled=TRUE;HIGHCONTRASTW hc={sizeof(hc),0,NULL};SystemParametersInfoW(SPI_GETCLIENTAREAANIMATION,0,&enabled,0);SystemParametersInfoW(SPI_GETHIGHCONTRAST,sizeof(hc),&hc,0);contrast=(hc.dwFlags&HCF_HIGHCONTRASTON)!=0;reduced=forcedReduced||!enabled||contrast;if(reduced)clearVelocities();}
static int loadFonts(void){
 wchar_t root[MAX_PATH];DWORD n=GetModuleFileNameW(NULL,root,MAX_PATH);if(!n||n>=MAX_PATH)return 0;wchar_t *slash=wcsrchr(root,L'\\');if(!slash)return 0;*slash=0;
 for(int i=0;i<2;i++){if(swprintf(fontPaths[i],MAX_PATH,L"%ls\\Fonts\\manrope-%ls.ttf",root,i?L"semibold":L"regular")<0||!AddFontResourceExW(fontPaths[i],FR_PRIVATE,NULL))return 0;}return 1;
}
#include "SessionFonts.h"
static int compareDouble(const void *a,const void *b){double x=*(const double*)a,y=*(const double*)b;return (x>y)-(x<y);}
static double percentile(double *values,unsigned count,double fraction){if(!count)return 0;qsort(values,count,sizeof(double),compareDouble);return values[(unsigned)((count-1)*fraction)];}
static void cleanup(void){
 restoreSessionFonts();
 if(workAreaChanged)SystemParametersInfoW(SPI_SETWORKAREA,0,&savedWorkArea,SPIF_SENDCHANGE);
 clearTools();
 if(toolComInitialised)CoUninitialize();
 stopClock(&frameClock);
 releaseSurface(&skin);rgba=NULL;releaseSurface(&brand);releaseSurface(&paintSurface);releaseSurface(&transitionSurface);
 if(metricsPath){
   HANDLE file=CreateFileW(metricsPath,GENERIC_WRITE,0,NULL,CREATE_NEW,FILE_ATTRIBUTE_NORMAL,NULL);
   if(file!=INVALID_HANDLE_VALUE){char json[768];int length=snprintf(json,sizeof(json),"{\"paintCount\":%u,\"meanPaintMs\":%.3f,\"p95PaintMs\":%.3f,\"maxPaintMs\":%.3f,\"p50IntervalMs\":%.3f,\"p95IntervalMs\":%.3f,\"elapsedSeconds\":%.3f,\"fontVerified\":%s,\"reducedMotion\":%s}\n",paints,paints?paintTotal/paints:0,percentile(paintSamples,sampleCount,.95),paintMax,percentile(intervalSamples,intervalCount,.5),percentile(intervalSamples,intervalCount,.95),now()-started,fontVerified?"true":"false",reduced?"true":"false");DWORD written;if(length>0&&length<(int)sizeof(json))WriteFile(file,json,(DWORD)length,&written,NULL);CloseHandle(file);}
   LocalFree(metricsPath);
 }
 for(int b=0;b<2;b++){
   for(int s=0;s<49;s++)if(fonts[b][s])DeleteObject(fonts[b][s]);
 }
 for(int i=0;i<2;i++)if(*fontPaths[i])RemoveFontResourceExW(fontPaths[i],FR_PRIVATE,NULL);
 if(editBrush)DeleteObject(editBrush);
}
static int save(const wchar_t *path,int w,int h,int account){
 BITMAPINFO bmi={0};bmi.bmiHeader.biSize=sizeof(BITMAPINFOHEADER);bmi.bmiHeader.biWidth=w;bmi.bmiHeader.biHeight=-h;bmi.bmiHeader.biPlanes=1;bmi.bmiHeader.biBitCount=32;
 void *pixels=NULL;HDC dc=CreateCompatibleDC(NULL);HBITMAP bmp=CreateDIBSection(dc,&bmi,DIB_RGB_COLORS,&pixels,NULL,0);if(!bmp){DeleteDC(dc);return 2;}HGDIOBJ old=SelectObject(dc,bmp);page=account;scene(dc,w,h,0);GdiFlush();
 // GDI writes undefined alpha for text, fills and blits. The preview is
 // already composited. A viewer must never punch through those pixels.
 for(int i=0;i<w*h;i++)((uint32_t*)pixels)[i]|=0xff000000u;
 BITMAPFILEHEADER header={0};header.bfType=0x4D42;header.bfOffBits=sizeof(header)+sizeof(BITMAPINFOHEADER);header.bfSize=header.bfOffBits+w*h*4;HANDLE f=CreateFileW(path,GENERIC_WRITE,0,NULL,CREATE_NEW,FILE_ATTRIBUTE_NORMAL,NULL);int result=2;
 if(f!=INVALID_HANDLE_VALUE){DWORD written;result=!(WriteFile(f,&header,sizeof(header),&written,NULL)&&written==sizeof(header)&&WriteFile(f,&bmi.bmiHeader,sizeof(BITMAPINFOHEADER),&written,NULL)&&written==sizeof(BITMAPINFOHEADER)&&WriteFile(f,pixels,w*h*4,&written,NULL)&&written==(DWORD)(w*h*4));CloseHandle(f);}
 SelectObject(dc,old);DeleteObject(bmp);DeleteDC(dc);return fontVerified&&brand.dc?result:3;
}
static void setPanel(enum Panel next,int nextFocus){
 if(next!=panel){
   if(panel)previousPanel=panel;
   if(panel&&next&&!reduced){panelSwap=0;swapVelocity=0;}
   else panelSwap=1;
   panel=next;
   if(panel==TOOLS){loadTools();toolsPage=0;nextFocus=peToolCount?200:212;}
   hot=pressed=-1;
   memset(toolHover,0,sizeof(toolHover));memset(toolVelocity,0,sizeof(toolVelocity));
   memset(toolPress,0,sizeof(toolPress));memset(toolPressVelocity,0,sizeof(toolPressVelocity));
 }
 pendingFocus=-1;focus=nextFocus;
 if(reduced)toolsPose=panel!=NONE;
}
static void dismissPanel(void){
 if(panel>=SHUT_CONFIRM)setPanel(POWER,panel==SHUT_CONFIRM?201:200);
 else if(panel==ABOUT)setPanel(MORE,201);
 else setPanel(NONE,visibleDock());
}
static void activate(int id){
 if(id>=200&&id<=214){
   if(!toolEnabled(id))return;
   if(id==212)setPanel(NONE,visibleDock());
   else if(panel==TOOLS){
     if(id==213||id==214){toolsPage+=id==213?-1:1;focus=200;if(!reduced){panelSwap=0;swapVelocity=0;}}
     else if(runTool(toolsPage*12+id-200))setPanel(NONE,2);
   }else if(panel==MORE)setPanel(id==200?TOOLS:ABOUT,200);
   else if(panel==ABOUT)dismissPanel();
   else if(panel==POWER)setPanel(id==200?RESTART_CONFIRM:SHUT_CONFIRM,200);
   else if(id==200)setPanel(NONE,4);
   else if(peMode&&genuinePe()){
     const wchar_t *command=panel==SHUT_CONFIRM?L"shutdown":L"reboot";
     if((INT_PTR)ShellExecuteW(setupWindow,L"open",L"X:\\Windows\\System32\\wpeutil.exe",command,NULL,SW_HIDE)<=32)
       MessageBoxW(setupWindow,L"Windows could not start this power action. Your setup choices are still here.",L"Power",MB_OK|MB_ICONINFORMATION);
   }else setPanel(NONE,4); // Inert desktop preview.
   return;
 }
 if(id==0){
   setPanel(NONE,-1);target=1;
   if(keyboardFocus)pendingFocus=100;
 }else if(id==1){
   setPanel(NONE,1);if(peMode)openSourceFiles();
 }else if(id>=2&&id<=4){
   enum Panel menu=id==2?TOOLS:id==3?MORE:POWER;
   if(visibleDock()==id)setPanel(NONE,id);
   else setPanel(menu,200);
 }else if(panel||target<.5)return;
 else if(id==5){target=0;pendingFocus=-1;focus=0;}
 else if(id==7){automaticSignin=!automaticSignin;formError=NULL;}
 else if(id==8){
   helloAfterSetup=!helloAfterSetup;formError=NULL;
   InvalidateRect(inputs[2],NULL,FALSE);
 }
 else if(id==6&&passwordReady()&&!setupProcess){
   if(startWindowsSetup(setupWindow,inputs,automaticSignin,helloAfterSetup,&formError)){
     startingSetup=1;pendingFocus=-1;pressed=hot=-1;
     for(int i=0;i<4;i++)ShowWindow(inputs[i],SW_HIDE);
   }else if(!GetWindowTextLengthW(inputs[0]))pendingFocus=100;
 }
 if(reduced){page=target;checkPose[0]=automaticSignin;checkPose[1]=helloAfterSetup;}
}
static void syncControls(HWND hwnd){
 RECT r;GetClientRect(hwnd,&r);
 if(!r.right||!r.bottom)return;
 int next=scaleFor(r.right,r.bottom);
 if(next!=scalePercent){
   scalePercent=next;
   int size=max(1,device(15));
   HDC dc=GetDC(hwnd);setupFont(dc,size,0);ReleaseDC(hwnd,dc);
   for(int i=0;i<4;i++)SendMessageW(inputs[i],WM_SETFONT,(WPARAM)fonts[0][size],TRUE);
 }
 r.right=logical(r.right);r.bottom=logical(r.bottom);
 for(int i=0;i<4;i++){
   RECT f=fieldRect(i,r.right,r.bottom);
   int left=device(f.left+46),top=device(middle(f)-11),wide=device(widthOf(f)-60);
   RECT old;GetWindowRect(inputs[i],&old);MapWindowPoints(NULL,hwnd,(POINT*)&old,2);
   if(old.left!=left||old.top!=top||widthOf(old)!=wide||heightOf(old)!=device(24))MoveWindow(inputs[i],left,top,wide,device(24),TRUE);
   int visible=!startingSetup&&target>.5&&page>.995&&!panel&&toolsPose<.001&&(i!=3||passwordState!=BLANK);
   if(((GetWindowLongPtrW(inputs[i],GWL_STYLE)&WS_VISIBLE)!=0)!=visible)ShowWindow(inputs[i],visible?SW_SHOWNA:SW_HIDE);
 }
 if(pendingFocus>=100&&target>.5&&page>.995&&!panel&&toolsPose<.001){int id=pendingFocus;pendingFocus=-1;focus=-1;SetFocus(inputs[id-100]);}
}
static void stepFocus(HWND hwnd,int backwards){
 if(panel){
   int order[20],count=0;for(int i=200;i<=214;i++)if(toolEnabled(i))order[count++]=i;for(int i=0;i<5;i++)order[count++]=i;
   int index=-1;for(int i=0;i<count;i++)if(order[i]==focus)index=i;focus=order[index<0?(backwards?count-1:0):(index+(backwards?count-1:1))%count];keyboardFocus=1;SetFocus(hwnd);InvalidateRect(hwnd,NULL,FALSE);return;
 }
 const int accountOrder[]={100,101,102,103,7,8,5,6,0,1,2,3,4};
 int order[13],count=0;
 if(target>.5){
   for(int i=0;i<13;i++){
     int id=accountOrder[i];
     if((id==103&&passwordState==BLANK)||(id==6&&!passwordReady()))continue;
     order[count++]=id;
   }
 }
 else for(int i=0;i<5;i++)order[count++]=i;
 HWND active=GetFocus();int current=pendingFocus>=100?pendingFocus:focus;
 for(int i=0;i<4;i++)if(active==inputs[i])current=100+i;
 int index=-1;for(int i=0;i<count;i++)if(order[i]==current)index=i;
 int next=order[index<0?(backwards?count-1:0):(index+(backwards?count-1:1))%count];
 keyboardFocus=1;
 if(next>=100){pendingFocus=next;focus=-1;syncControls(hwnd);}
 else{pendingFocus=-1;focus=next;SetFocus(hwnd);}
 InvalidateRect(hwnd,NULL,FALSE);
}
static int hitControl(HWND hwnd,POINT point){
 RECT client;GetClientRect(hwnd,&client);
 client.right=logical(client.right);client.bottom=logical(client.bottom);
 point.x=logical(point.x);point.y=logical(point.y);
 for(int i=0;i<5;i++){RECT r=bounds(i,client.right,client.bottom);if(PtInRect(&r,point))return i;}
 if(panel){if(toolsPose<.75||panelSwap<(panel>=SHUT_CONFIRM?.95:.45))return -1;for(int i=200;i<=214;i++){RECT r=toolBounds(i,client.right,client.bottom);if(toolEnabled(i)&&PtInRect(&r,point))return i;}return -1;}
 if(toolsPose>.001)return -1;
 if(target>.5&&page>.995){
   for(int i=0;i<4;i++){RECT r=fieldRect(i,client.right,client.bottom);if((i!=3||passwordState!=BLANK)&&PtInRect(&r,point))return 100+i;}
   for(int i=5;i<9;i++){RECT r=bounds(i,client.right,client.bottom);if((i!=6||passwordReady())&&PtInRect(&r,point))return i;}
 }
 return -1;
}
static void passwordChanged(HWND hwnd){
 int wasBlank=passwordState==BLANK;
 int length=GetWindowTextLengthW(inputs[2]),repeat=GetWindowTextLengthW(inputs[3]);
 if(!length){
   passwordState=BLANK;
   if(repeat)SetWindowTextW(inputs[3],L"");
   SendMessageW(inputs[3],EM_EMPTYUNDOBUFFER,0,0);
 }else if(!repeat)passwordState=UNCONFIRMED;
 else if(repeat<length)passwordState=INCOMPLETE;
 else if(repeat!=length||length>256)passwordState=MISMATCH;
 else{
   wchar_t password[257]={0},confirmation[257]={0};
   int n=GetWindowTextW(inputs[2],password,257);
   int m=GetWindowTextW(inputs[3],confirmation,257);
   passwordState=n==length&&m==length&&!wcscmp(password,confirmation)?MATCHED:MISMATCH;
   SecureZeroMemory(password,sizeof(password));
   SecureZeroMemory(confirmation,sizeof(confirmation));
 }
 if(wasBlank!=(passwordState==BLANK)){
   confirmPose=reduced?1:0;confirmVelocity=0;
   syncControls(hwnd);
 }
}
static int createInputs(HWND hwnd){
 HDC dc=GetDC(hwnd);setupFont(dc,15,0);ReleaseDC(hwnd,dc);
 for(int i=0;i<4;i++){
   inputs[i]=CreateWindowExW(0,L"EDIT",L"",WS_CHILD|WS_TABSTOP|ES_AUTOHSCROLL|(i>=2?ES_PASSWORD:0),0,0,10,26,hwnd,(HMENU)(INT_PTR)(100+i),GetModuleHandleW(NULL),NULL);
   if(!inputs[i])return 0;
   SendMessageW(inputs[i],WM_SETFONT,(WPARAM)fonts[0][15],TRUE);
   SendMessageW(inputs[i],EM_SETLIMITTEXT,i>=2?256:64,0);
   if(i>=2)SendMessageW(inputs[i],EM_SETPASSWORDCHAR,0x2022,0);
   editProc[i]=(WNDPROC)SetWindowLongPtrW(inputs[i],GWLP_WNDPROC,(LONG_PTR)inputProc);
   if(!editProc[i])return 0;
 }
 editBrush=CreateSolidBrush(well);liveControls=1;return editBrush!=NULL;
}
static void advanceMotion(double dt){
 confirmPose=reduced?passwordState!=BLANK:spring(confirmPose,&confirmVelocity,passwordState!=BLANK,dt,32);
 toolsPose=reduced?panel!=NONE:spring(toolsPose,&toolsVelocity,panel!=NONE,dt,32);
 panelSwap=reduced?1:spring(panelSwap,&swapVelocity,1,dt,32);
 RECT dest=bounds(visibleDock(),800,600);
 int left=dest.left-dockRect(800,600).left;
 dockLeft=reduced?left:spring(dockLeft,&leftVelocity,left,dt,34);
 dockWidth=reduced?widthOf(dest):spring(dockWidth,&widthVelocity,widthOf(dest),dt,34);
 for(int i=0;i<15;i++){
   toolHover[i]=reduced?(hot==200+i):spring(toolHover[i],&toolVelocity[i],hot==200+i,dt,48);
   toolPress[i]=reduced?0:spring(toolPress[i],&toolPressVelocity[i],pressed==200+i,dt,54);
 }
}
static LRESULT CALLBACK proc(HWND hwnd,UINT msg,WPARAM wp,LPARAM lp){
 if(startingSetup){
   if((msg==WM_KEYDOWN&&wp==VK_ESCAPE)||msg==WM_HOTKEY||msg==WM_CLOSE){
     startingSetup=0;syncControls(hwnd);InvalidateRect(hwnd,NULL,FALSE);
     if(msg==WM_KEYDOWN)return 0;
   }else if(msg==WM_KEYDOWN||msg==WM_LBUTTONDOWN||msg==WM_LBUTTONUP||msg==WM_MOUSEMOVE)return 0;
 }
 switch(msg){
 case WM_CREATE:settings();if(!createInputs(hwnd))return -1;lastTime=now();SetTimer(hwnd,1,15,NULL);return 0;
 case WM_SIZE:if(liveControls)syncControls(hwnd);InvalidateRect(hwnd,NULL,FALSE);return 0;
 case WM_ENTERSIZEMOVE:if(frameClock.timer)SetTimer(hwnd,1,15,NULL);return 0;
 case WM_EXITSIZEMOVE:if(frameClock.timer){KillTimer(hwnd,1);lastTime=now();frameClock.next=lastTime+frameClock.interval;if(!armClock(&frameClock,lastTime))SetTimer(hwnd,1,15,NULL);}return 0;
 case WM_COMMAND:
   if(!liveControls||LOWORD(wp)<100||LOWORD(wp)>103)return 0;
   if(HIWORD(wp)==EN_SETFOCUS){focus=-1;pendingFocus=-1;}
   if(HIWORD(wp)==EN_CHANGE){
     int id=LOWORD(wp)-100;
     typingPulse[id]=1;formError=NULL;
     if(id>=2)passwordChanged(hwnd);
     InvalidateRect(hwnd,NULL,FALSE);
   }else if(HIWORD(wp)==EN_SETFOCUS||HIWORD(wp)==EN_KILLFOCUS)InvalidateRect(hwnd,NULL,FALSE);
   return 0;
 case WM_CTLCOLOREDIT:SetTextColor((HDC)wp,contrast?GetSysColor(COLOR_WINDOWTEXT):ink);SetBkColor((HDC)wp,contrast?GetSysColor(COLOR_WINDOW):well);return (LRESULT)(contrast?GetSysColorBrush(COLOR_WINDOW):editBrush);
 case WM_GETMINMAXINFO:{RECT needed={0,0,800,600};AdjustWindowRectEx(&needed,WS_OVERLAPPEDWINDOW,FALSE,0);((MINMAXINFO*)lp)->ptMinTrackSize=(POINT){needed.right-needed.left,needed.bottom-needed.top};return 0;}
 case WM_SETTINGCHANGE:
   settings();
   if(reduced){page=target;advanceMotion(0);syncControls(hwnd);}
   RedrawWindow(hwnd,NULL,NULL,RDW_INVALIDATE|RDW_ALLCHILDREN);
   return 0;
 case WM_MOUSEMOVE:{POINT p={GET_X_LPARAM(lp),GET_Y_LPARAM(lp)};hot=hitControl(hwnd,p);TRACKMOUSEEVENT track={sizeof(track),TME_LEAVE,hwnd,0};TrackMouseEvent(&track);if(reduced){for(int i=0;i<9;i++)hover[i]=hot==i;for(int i=0;i<15;i++)toolHover[i]=hot==200+i;InvalidateRect(hwnd,NULL,FALSE);}return 0;}
 case WM_MOUSELEAVE:hot=-1;if(reduced){advanceMotion(0);for(int i=0;i<9;i++)hover[i]=0;InvalidateRect(hwnd,NULL,FALSE);}return 0;
 case WM_LBUTTONDOWN:{
   POINT p={GET_X_LPARAM(lp),GET_Y_LPARAM(lp)};
   hot=hitControl(hwnd,p);keyboardFocus=0;
   if(hot>=100&&hot<104){focus=-1;SetFocus(inputs[hot-100]);return 0;}
   SetFocus(hwnd);pressed=hot;SetCapture(hwnd);InvalidateRect(hwnd,NULL,FALSE);return 0;
 }
 case WM_LBUTTONUP:{
   POINT p={GET_X_LPARAM(lp),GET_Y_LPARAM(lp)};
   int clicked=pressed;pressed=-1;ReleaseCapture();
   if(clicked>=0&&clicked==hitControl(hwnd,p)){focus=clicked;activate(clicked);syncControls(hwnd);}
   InvalidateRect(hwnd,NULL,FALSE);return 0;
 }
 case WM_CAPTURECHANGED:pressed=-1;InvalidateRect(hwnd,NULL,FALSE);return 0;
 case WM_KEYDOWN:
   keyboardFocus=1;
   if(wp==VK_TAB)stepFocus(hwnd,(GetKeyState(VK_SHIFT)&0x8000)!=0);
   else if((wp==VK_LEFT||wp==VK_RIGHT)&&focus>=0&&focus<5)
     focus=(focus+(wp==VK_LEFT?4:1))%5;
   else if(panel&&focus>=200&&(wp==VK_DOWN||wp==VK_UP||wp==VK_LEFT||wp==VK_RIGHT)){
     int stride=panel==TOOLS&&(wp==VK_DOWN||wp==VK_UP)?2:1;
     int next=focus+(wp==VK_LEFT||wp==VK_UP?-stride:stride);
     if(toolEnabled(next))focus=next;
   }
   else if(wp==VK_ESCAPE){
     if(panel)dismissPanel();
     else{target=0;pendingFocus=-1;focus=0;if(reduced)page=0;SetFocus(hwnd);}
   }else if((wp==VK_RETURN||wp==VK_SPACE)&&!(lp&(1L<<30))&&
           !(panel>=SHUT_CONFIRM&&focus==201&&panelSwap<.95))activate(focus);
   syncControls(hwnd);InvalidateRect(hwnd,NULL,FALSE);return 0;
 case WM_TIMER:{
   // Keep the answer in RAM until reboot: a bootstrap process can finish while
   // Windows Setup's child is still consuming it. Never steal focus from Setup.
   if(setupProcess&&WaitForSingleObject(setupProcess,0)==WAIT_OBJECT_0){
     CloseHandle(setupProcess);setupProcess=NULL;
     startingSetup=0;syncControls(hwnd);InvalidateRect(hwnd,NULL,FALSE);
   }
   double t=now(),dt=t-lastTime,oldPage=page,oldTools=toolsPose;lastTime=t;
   if(measureMode&&t-started>=16){PostMessageW(hwnd,WM_CLOSE,0,0);return 0;}
   if(IsIconic(hwnd)||!IsWindowVisible(hwnd)||(peMode&&GetForegroundWindow()!=hwnd))return 0;
   if(startingSetup){if(!reduced)InvalidateRect(hwnd,NULL,FALSE);return 0;}
   if(dt>.1)dt=.1;
   if(demo)target=fmod(t-started,8)>3?1:0;
   advanceMotion(dt);
   page=reduced?target:spring(page,&pageVelocity,target,dt,32);
   if(oldPage!=page||oldTools!=toolsPose||pendingFocus>=100)syncControls(hwnd);
   for(int i=0;i<9;i++)hover[i]=reduced?(hot==i):spring(hover[i],&hoverVelocity[i],hot==i,dt,48);
   for(int i=0;i<7;i++)pressPose[i]=reduced?(pressed==i):spring(pressPose[i],&pressVelocity[i],pressed==i,dt,60);
   POINT mouse;GetCursorPos(&mouse);HWND active=GetFocus();int feedbackChanged=0;
   for(int i=0;i<4;i++){RECT r;GetWindowRect(inputs[i],&r);int over=hot==100+i||(IsWindowVisible(inputs[i])&&PtInRect(&r,mouse));if(reduced&&(fieldHover[i]!=over||fieldFocus[i]!=(active==inputs[i])))feedbackChanged=1;fieldHover[i]=reduced?over:spring(fieldHover[i],&fieldVelocity[i],over,dt,44);fieldFocus[i]=reduced?(active==inputs[i]):spring(fieldFocus[i],&focusVelocity[i],active==inputs[i],dt,44);typingPulse[i]=reduced?0:follow(typingPulse[i],0,dt);}
   checkPose[0]=reduced?automaticSignin:spring(checkPose[0],&checkVelocity[0],automaticSignin,dt,40);checkPose[1]=reduced?helloAfterSetup:spring(checkPose[1],&checkVelocity[1],helloAfterSetup,dt,40);
   if(!reduced||oldPage!=page||oldTools!=toolsPose||feedbackChanged)InvalidateRect(hwnd,NULL,FALSE);
   return 0;
 }
 case WM_ERASEBKGND:return 1;
 case WM_PAINT:{
   double begin=now();PAINTSTRUCT ps;HDC dc=BeginPaint(hwnd,&ps);RECT r;GetClientRect(hwnd,&r);
   if(ensureSurface(&paintSurface,dc,r.right,r.bottom)){
     HDC back=paintSurface.dc;mapLayout(back);
     scene(back,logical(r.right),logical(r.bottom),reduced?0:begin-started);
     SetMapMode(back,MM_TEXT);
     BitBlt(dc,0,0,r.right,r.bottom,back,0,0,SRCCOPY);
   }
   EndPaint(hwnd,&ps);
   double elapsed=(now()-begin)*1000;if(sampleCount<8192)paintSamples[sampleCount++]=elapsed;if(lastPaint>0&&intervalCount<8192)intervalSamples[intervalCount++]=(begin-lastPaint)*1000;lastPaint=begin;paints++;paintTotal+=elapsed;if(elapsed>paintMax)paintMax=elapsed;return 0;}
 case WM_HOTKEY:if(peMode&&wp==1){ShowWindow(hwnd,SW_RESTORE);SetForegroundWindow(hwnd);}return 0;
 case WM_CLOSE:if(peMode){target=0;setPanel(NONE,0);if(reduced)page=0;syncControls(hwnd);InvalidateRect(hwnd,NULL,FALSE);return 0;}break;
 case WM_DESTROY:KillTimer(hwnd,1);if(peMode)UnregisterHotKey(hwnd,1);PostQuitMessage(0);return 0;
 }return DefWindowProcW(hwnd,msg,wp,lp);
}
static int motionChecks(void){
 double velocity=0,value=spring(0,&velocity,1,.1,38);
 int ok=fabs(value-(1-4.8*exp(-3.8)))<1e-10;
 double split=0,splitVelocity=0;
 for(int i=0;i<10;i++)split=spring(split,&splitVelocity,1,.01,38);
 ok=ok&&fabs(value-split)<1e-10&&fabs(velocity-splitVelocity)<1e-10;
 double previousVelocity=velocity;
 ok=ok&&spring(value,&velocity,0,0,38)==value&&velocity==previousVelocity;
 double reverse=spring(value,&velocity,0,.001,38);
 ok=ok&&reverse>value; // Velocity does not snap backwards on retarget.
 for(int i=0;i<30;i++)reverse=spring(reverse,&velocity,0,.01,38);
 ok=ok&&reverse>=0&&reverse<.001;
 value=0;velocity=0;
 for(int i=0;i<1000;i++){value=spring(value,&velocity,(i/9)%2,.004,48);ok=ok&&isfinite(value)&&isfinite(velocity)&&value>=0&&value<=1;}
 pageVelocity=40;clearVelocities();ok=ok&&spring(1,&pageVelocity,1,.02,38)==1;
 HDC reference=GetDC(NULL);if(!reference)return 0;
 DWORD before=GetGuiResources(GetCurrentProcess(),GR_GDIOBJECTS);Surface surface={0};
 ok=ok&&ensureSurface(&surface,reference,64,64);
 if(surface.dc){
   HDC cached=surface.dc;HBITMAP bitmap=surface.bitmap;SetPixel(surface.dc,0,0,RGB(12,34,56));
   for(int i=0;i<1000;i++)ok=ok&&ensureSurface(&surface,reference,64,64)&&surface.dc==cached&&surface.bitmap==bitmap;
   ok=ok&&!ensureSurface(&surface,reference,0,64)&&surface.dc==cached&&GetPixel(surface.dc,0,0)==RGB(12,34,56);
   for(int i=0;i<100;i++)ok=ok&&ensureSurface(&surface,reference,i%2?96:64,64);
 }
 releaseSurface(&surface);GdiFlush();ok=ok&&GetGuiResources(GetCurrentProcess(),GR_GDIOBJECTS)==before;ReleaseDC(NULL,reference);
 return ok;
}
int WINAPI wWinMain(HINSTANCE instance,HINSTANCE previous,LPWSTR command,int show){
 (void)previous;(void)command;SetProcessDPIAware();if(!loadFonts()){MessageBoxW(NULL,L"The setup fonts are missing.",L"TechLoungeOS",MB_OK|MB_ICONERROR);cleanup();return 3;}
 int argc;LPWSTR *argv=CommandLineToArgvW(GetCommandLineW(),&argc);if(!argv){cleanup();return 2;}
 toolComInitialised=SUCCEEDED(CoInitializeEx(NULL,COINIT_APARTMENTTHREADED));
 if(argc==2&&!wcscmp(argv[1],L"--handofftest")){int ok=handoffChecks();LocalFree(argv);cleanup();return ok?0:7;}
 peMode=argc==2&&!wcscmp(argv[1],L"--pe");
 if(peMode&&!genuinePe()){MessageBoxW(NULL,L"The installer interface runs only in booted WinPE. Open without --pe for the harmless desktop preview.",L"TechLoungeOS",MB_OK|MB_ICONINFORMATION);LocalFree(argv);cleanup();return 8;}
 if(peMode)prepareStandardPeSession();
 if(argc==2&&!wcscmp(argv[1],L"--motiontest")){int ok=motionChecks();LocalFree(argv);cleanup();return ok?0:6;}
 if(argc==4&&!wcscmp(argv[1],L"--render")){int result=save(argv[2],1280,800,0);if(!result)result=save(argv[3],1280,800,1);LocalFree(argv);cleanup();return result;}
 if(argc==3&&!wcscmp(argv[1],L"--compact")){int result=save(argv[2],800,600,1);LocalFree(argv);cleanup();return result;}
 if(argc==2&&!wcscmp(argv[1],L"--selftest")){double a=follow(0,1,.05),b=follow(a,0,.05);int ok=a>.6&&a<.7&&b>0&&b<a&&fabs(follow(.4,1,0)-.4)<1e-9;for(int i=0;i<9;i++){RECT r=bounds(i,800,600);ok=ok&&r.left>=0&&r.right<=800&&r.top>=0&&r.bottom<=600;}
   ok=ok&&previousWord(L"hello world",11)==6&&previousWord(L"hello world   ",14)==6&&previousWord(L"hello/world",11)==6&&previousWord(L"",0)==0&&previousWord(L"one two",4)==0&&previousWord(L"caf\x00e9 monde",10)==5;
   RECT row=bounds(7,800,600);POINT label={row.right-20,(row.top+row.bottom)/2};ok=ok&&PtInRect(&row,label)&&(row.bottom-row.top)>18;
   for(int i=200;i<=214;i++){RECT r=toolBounds(i,800,600);ok=ok&&r.left>=0&&r.right<=800&&r.top>=0&&r.bottom<dockRect(800,600).top;}
   const int sizes[][2]={{640,480},{800,600},{1024,768},{1280,800},{1366,768},{1920,1080},{2560,1440},{3840,2160}};
   for(unsigned i=0;i<sizeof(sizes)/sizeof(*sizes);i++){
     scalePercent=scaleFor(sizes[i][0],sizes[i][1]);
     int w=logical(sizes[i][0]),h=logical(sizes[i][1]);
     RECT a=accountRect(w,h),bar=dockRect(w,h);
     ok=ok&&bar.left>=0&&a.top>55&&a.bottom<bar.top&&bar.bottom<=h;
     for(int id=0;id<5;id++){
       RECT r=bounds(id,w,h);
       ok=ok&&r.left>bar.left&&r.right<bar.right&&r.top>bar.top&&r.bottom<bar.bottom;
     }
     for(int count=0;count<=96;count++){
       peToolCount=count;RECT tools=toolsRect(w,h);
       ok=ok&&tools.top>55&&tools.bottom<bar.top;
       if(count)ok=ok&&toolBounds(200+min(count,12)-1,w,h).bottom<toolBounds(213,w,h).top;
     }
   }
   peToolCount=0;
   LocalFree(argv);cleanup();return ok?0:4;}
 int formtest=argc==2&&!wcscmp(argv[1],L"--formtest");
 forcedLegacyClock=argc>=2&&!wcscmp(argv[1],L"--measure-fallback");measureMode=forcedLegacyClock||(argc>=2&&(!wcscmp(argv[1],L"--measure")||!wcscmp(argv[1],L"--measure-static")));forcedReduced=argc>=2&&(!wcscmp(argv[1],L"--demo-static")||!wcscmp(argv[1],L"--measure-static"));demo=measureMode||forcedReduced||(argc>=2&&!wcscmp(argv[1],L"--demo"));if(demo&&argc==3){size_t bytes=(wcslen(argv[2])+1)*sizeof(wchar_t);metricsPath=LocalAlloc(LMEM_FIXED,bytes);if(metricsPath)memcpy(metricsPath,argv[2],bytes);}LocalFree(argv);started=now();WNDCLASSW wc={0};wc.lpfnWndProc=proc;wc.hInstance=instance;wc.lpszClassName=L"TlosSetupPreview";wc.hCursor=LoadCursorW(NULL,IDC_ARROW);if(!RegisterClassW(&wc)){cleanup();return 2;}
 HWND hwnd=CreateWindowExW(0,wc.lpszClassName,peMode?L"TechLoungeOS Windows Setup":L"TechLoungeOS WinPE - design preview",(peMode?WS_POPUP:WS_OVERLAPPEDWINDOW)|WS_CLIPCHILDREN,peMode?0:CW_USEDEFAULT,peMode?0:CW_USEDEFAULT,peMode?GetSystemMetrics(SM_CXSCREEN):1280,peMode?GetSystemMetrics(SM_CYSCREEN):840,NULL,NULL,instance,NULL);if(!hwnd){cleanup();return 2;}
 setupWindow=hwnd;
 if(peMode){
   SetWindowTextW(hwnd,L"TechLoungeOS Windows Setup");show=SW_SHOW;RegisterHotKey(hwnd,1,MOD_CONTROL|MOD_ALT,VK_HOME);
   if(SystemParametersInfoW(SPI_GETWORKAREA,0,&savedWorkArea,0)){
     RECT area={0,0,GetSystemMetrics(SM_CXSCREEN),GetSystemMetrics(SM_CYSCREEN)-96};
     workAreaChanged=SystemParametersInfoW(SPI_SETWORKAREA,0,&area,SPIF_SENDCHANGE)!=0;
   }
 }
 if(formtest){
   page=target=1;syncControls(hwnd);int ok=passwordReady()&&!(GetWindowLongPtrW(inputs[3],GWL_STYLE)&WS_VISIBLE);
   for(int i=0;i<4;i++)ok=ok&&!GetWindowTextLengthW(inputs[i]);
   SetWindowTextW(inputs[0],L"Alex");
   ok=ok&&!GetWindowTextLengthW(inputs[1]);
   activate(6);ok=ok&&formError==previewReady&&!setupProcess;
   SetWindowTextW(inputs[2],L"fixture-only");
   ok=ok&&passwordState==UNCONFIRMED&&!passwordReady()&&(GetWindowLongPtrW(inputs[3],GWL_STYLE)&WS_VISIBLE);
   activate(6);ok=ok&&!formError;
   SetWindowTextW(inputs[3],L"fixture");
   ok=ok&&passwordState==INCOMPLETE&&confirmationWrong()&&!passwordReady();
   SetWindowTextW(inputs[3],L"fixture-Only");
   ok=ok&&passwordState==MISMATCH&&!passwordReady();
   activate(6);ok=ok&&!formError&&!setupProcess;
   SetWindowTextW(inputs[3],L"fixture-only");activate(6);
   ok=ok&&passwordState==MATCHED&&passwordReady()&&formError==previewReady&&!setupProcess;
   SetWindowTextW(inputs[2],L"new-fixture");ok=ok&&!passwordReady()&&passwordState==MISMATCH;
   SetWindowTextW(inputs[2],L"");
   ok=ok&&passwordReady()&&!GetWindowTextLengthW(inputs[3])&&!(GetWindowLongPtrW(inputs[3],GWL_STYLE)&WS_VISIBLE);
   SetWindowTextW(inputs[2],L"new-fixture");ok=ok&&!passwordReady()&&!GetWindowTextLengthW(inputs[3]);
   SetWindowTextW(inputs[3],L"new-fixture ");ok=ok&&passwordState==MISMATCH&&!passwordReady();
   SetWindowTextW(inputs[2],L"");
   wchar_t observed[64];SetWindowTextW(inputs[0],L"one two three");SendMessageW(inputs[0],EM_SETSEL,13,13);deleteWord(inputs[0]);GetWindowTextW(inputs[0],observed,64);ok=ok&&!wcscmp(observed,L"one two ");
   SendMessageW(inputs[0],EM_SETSEL,0,3);deleteWord(inputs[0]);GetWindowTextW(inputs[0],observed,64);ok=ok&&!wcscmp(observed,L" two ");
   activate(7);ok=ok&&!automaticSignin;activate(7);ok=ok&&automaticSignin;
   activate(8);ok=ok&&helloAfterSetup&&!passwordReady();activate(8);ok=ok&&!helloAfterSetup&&passwordReady();
   activate(2);toolsPose=1;syncControls(hwnd);ok=ok&&panel&&focus==212&&!(GetWindowLongPtrW(inputs[0],GWL_STYLE)&WS_VISIBLE);
   stepFocus(hwnd,0);ok=ok&&focus==0;stepFocus(hwnd,1);ok=ok&&focus==212;
   peToolCount=25;toolsPage=0;activate(214);ok=ok&&toolsPage==1;activate(214);ok=ok&&toolsPage==2&&!toolEnabled(201);activate(214);ok=ok&&toolsPage==2;activate(213);ok=ok&&toolsPage==1;
   activate(212);toolsPose=0;syncControls(hwnd);ok=ok&&!panel&&(GetWindowLongPtrW(inputs[0],GWL_STYLE)&WS_VISIBLE);clearTools();
   // Exercise the real controls without permitting a deployment or power action.
   SetWindowTextW(inputs[0],L"Alex");
   activate(3);ok=ok&&panel==MORE&&focus==200;
   activate(201);ok=ok&&panel==ABOUT&&focus==200;
   SendMessageW(hwnd,WM_KEYDOWN,VK_ESCAPE,0);ok=ok&&panel==MORE&&focus==201;
   activate(4);ok=ok&&panel==POWER&&focus==200;
   SendMessageW(hwnd,WM_KEYDOWN,VK_RETURN,0);ok=ok&&panel==RESTART_CONFIRM&&focus==200;
   SendMessageW(hwnd,WM_KEYDOWN,VK_RETURN,1L<<30);ok=ok&&panel==RESTART_CONFIRM&&focus==200;
   activate(200);ok=ok&&panel==NONE&&focus==4;
   activate(4);activate(201);ok=ok&&panel==SHUT_CONFIRM&&focus==200;
   dismissPanel();ok=ok&&panel==POWER&&focus==201;
   dismissPanel();ok=ok&&panel==NONE&&focus==4;
   SendMessageW(hwnd,WM_KEYDOWN,VK_RIGHT,0);ok=ok&&focus==0;
   GetWindowTextW(inputs[0],observed,64);ok=ok&&!wcscmp(observed,L"Alex");
   reduced=1;activate(4);advanceMotion(.01);syncControls(hwnd);
   ok=ok&&toolsPose==1&&panelSwap==1&&!(GetWindowLongPtrW(inputs[0],GWL_STYLE)&WS_VISIBLE);
   activate(4);advanceMotion(.01);syncControls(hwnd);
   ok=ok&&toolsPose==0&&(GetWindowLongPtrW(inputs[0],GWL_STYLE)&WS_VISIBLE);
   SetWindowTextW(inputs[0],L"");
   ok=ok&&!startWindowsSetup(hwnd,inputs,0,0,&formError)&&formError&&!setupProcess;
   SetWindowTextW(inputs[0],L"Alex");ok=ok&&!formError;
   DestroyWindow(hwnd);cleanup();return ok?0:5;
 }
 ShowWindow(hwnd,show);
 if(!forcedLegacyClock&&startClock(&frameClock,hwnd,now())){
   if(peMode&&frameClock.refresh>60)frameClock.interval=1./60;
   KillTimer(hwnd,1);
 }
 MSG msg;int running=1;
 while(running){
   DWORD ready=MsgWaitForMultipleObjectsEx(frameClock.timer?1:0,frameClock.timer?&frameClock.timer:NULL,INFINITE,QS_ALLINPUT,MWMO_INPUTAVAILABLE);
   if(ready==WAIT_FAILED){stopClock(&frameClock);SetTimer(hwnd,1,15,NULL);}
   if(frameClock.timer&&ready==WAIT_OBJECT_0){
     SendMessageW(hwnd,WM_TIMER,1,0);UpdateWindow(hwnd);
     frameClock.next+=IsIconic(hwnd)||!IsWindowVisible(hwnd)||(peMode&&GetForegroundWindow()!=hwnd)?.1:frameClock.interval;
     if(!armClock(&frameClock,now()))SetTimer(hwnd,1,15,NULL);
   }
   while(PeekMessageW(&msg,NULL,0,0,PM_REMOVE)){
   if(msg.message==WM_QUIT){running=0;break;}
   if(msg.message==WM_KEYDOWN&&msg.hwnd!=hwnd){
     if(msg.wParam==VK_ESCAPE){SendMessageW(hwnd,WM_KEYDOWN,VK_ESCAPE,0);continue;}
     if(msg.wParam==VK_TAB){stepFocus(hwnd,(GetKeyState(VK_SHIFT)&0x8000)!=0);continue;}
   }
   int input=0;for(int i=0;i<4;i++)if(msg.hwnd==inputs[i])input=1;
   if(input&&editShortcut(hwnd,&msg))continue;
   TranslateMessage(&msg);DispatchMessageW(&msg);
   }
 }
 cleanup();return 0;
}
