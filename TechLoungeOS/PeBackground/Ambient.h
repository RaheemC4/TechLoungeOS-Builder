#ifndef TLOS_AMBIENT_H
#define TLOS_AMBIENT_H
#include <stdint.h>
#include <math.h>
#include <string.h>

// The full-HD startup still and the live WinPE surface use the same light field.
#ifndef RW
#define RW 640
#define RH 360
#endif

static inline float pool(float x){return 1.f/(1.f+x*x);}
static inline unsigned channel(float v){return v<255.f?(unsigned)v:255u;}

static void RenderFrame(uint32_t *pixels,double t,int highContrast) {
    if(highContrast){memset(pixels,0,RW*RH*sizeof(*pixels));return;}
    // Move the crests independently. Keep the centre and the left caption area quiet.
    struct Column { float crest,fold,under,light,rose,sky,shadow,shade; } columns[RW];
    float time=(float)fmod(t,120.*3.141592653589793);
    for(int x=0;x<RW;x++){
        float u=(x+.5f)/RW;
        float a=sinf(5.6f*u-time*.30f+.5f);
        float b=cosf(6.7f*u+time*.20f);
        float tilt=1.025f-.84f*u;
        float sweep=.53f+.48f*sinf(time*.40f-1.12f);
        columns[x]=(struct Column){
            tilt+.19f*sinf(5.8f*u-1.75f+.56f*sinf(time*.25f))+.065f*a,
            tilt+.16f*sinf(6.3f*u-2.4f+.72f*cosf(time*.20f))+.105f+.05f*b,
            tilt+.31f+.14f*cosf(6.f*u+1.85f+.7f*sinf(time*.30f)),
            .35f+.55f*pool((u-sweep)*12.f)+.18f*b,
            .5f+.5f*cosf(8.f*u-time*.3f),
            pool((u-.86f-.13f*a)*4.f), pool((u-.2f)*6.f),
            pool((u-.5f)*9.f)
        };
    }
    for(int y=0;y<RH;y++){
        float v=(y+.5f)/RH;
        float haze=pool((v-.45f)*3.3f),base=pool((v-.89f)*5.f);
        for(int x=0;x<RW;x++){
            struct Column c=columns[x];
            float d=v-c.crest,e=v-c.fold,f=v-c.under;
            // Asymmetric light falloff gives the silk a bright rim and a translucent underside.
            float violet=pool(d*(d<0?18.f:6.f))*(.44f+c.light);
            float blue=pool(e*(e<0?35.f:8.f))*(.6f+c.sky*.6f);
            float lilac=pool(f*(f>0?48.f:10.f))*(.5f+.46f*c.rose);
            float rim=c.light*(pool(d*230.f)+.37f*pool((d+.014f)*290.f))
                     +.42f*pool(e*185.f)+.28f*pool(f*240.f);
            float sky=c.sky*haze,indigo=base*c.shadow;
            float pink=c.rose*violet;
            float shade=1.f-.74f*c.shade*pool((v-.845f)*8.f);
            unsigned r=channel(13+shade*(24*sky+23*indigo+59*violet+61*pink+12*blue+67*lilac+112*rim));
            unsigned g=channel(11+shade*(10*sky+12*indigo+24*violet+12*pink+38*blue+28*lilac+102*rim));
            unsigned b=channel(24+shade*(51*sky+48*indigo+97*violet+77*blue+62*lilac+93*rim));
            pixels[y*RW+x]=(r<<16)|(g<<8)|b;
        }
    }
    // Fine filaments open like a fan as the folds cross. Draw only their two
    // nearest scanlines, so the cost is proportional to width, not screen area.
    for(int i=1;i<=14;i++){
        float s=i/15.f;
        float pulse=.5f+.6f*sinf(time*.65f-i*.19f);
        for(int x=0;x<RW;x++){
            struct Column c=columns[x];
            float u=(x+.5f)/RW;
            float y=RH*(c.crest+s*(c.fold-c.crest)-.55f*s*(1-s)*c.sky)-.5f;
            if(y<0 || y>=RH-1)continue;
            float shine=pool((u-pulse)*33.f);
            float light=(4.f+26.f*shine)*(1-c.shade)*(.5f+c.sky);
            for(int j=0;j<2;j++){
                uint32_t *pixel=&pixels[((int)y+j)*RW+x],p=*pixel;
                float l=light*(1-fabsf(y-((int)y+j)));
                *pixel=(channel((p>>16)+l)<<16)|(channel(((p>>8)&255)+l)<<8)|channel((p&255)+l*1.6f);
            }
        }
    }
}
#endif
