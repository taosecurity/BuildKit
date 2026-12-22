// Which subrecords hold a FormID, by record type: facts read from xEdit's Starfield definitions (Core\wbDefinitionsSF1.pas and
// Core\wbDefinitionsCommon.pas of github.com/TES5Edit/TES5Edit, commit b0e67b16), which are under the Mozilla Public License
// 2.0 (https://mozilla.org/MPL/2.0/). None of xEdit's code, comments or field names is here. A script made this file; don't edit it.
namespace BuildKit.Tests;

/// <summary>One line for each record type: its subrecords in their order. DSDL@ is one FormID, DEST:8 is stored with at least 8
/// bytes (given only for the first subrecord of a group), and parentheses hold subrecords that belong together. +1 is a group
/// that several types share, +components the component data, whose kinds have a line for each class name.
/// <para>FormIDs among other values stand after #, in the order of the data: @ is a FormID, a number that many bytes, z text
/// with a zero at its end, s2 and s4 text with its length in front in 2 or 4 bytes. [..] is a list to the end of the data,
/// 4[..] one with its count in front in 4 bytes (2 and 1 the same), 16*[..] has 16 entries, and the count of ?[..] is stored
/// elsewhere. One of the kinds in &lt;..|..&gt; is there, which another value decides. VMAD#scripts is script data.</para></summary>
internal static class LinkFields
{
    public const string Table = """
        +1 (MODL:1 MOLM#2[@] FLLD MODC XFLG)
        +2 (DEST:8 DAMC#[@,4,@] DSDL@ (DSTD#8,@,@,8:24 DSTA (DMDL:1 FLLD DMDS@) DSTF))
        +3 (CITC:4 (CTDA#4,<4|@>,4,<4|@>,<4|@>,4,<4|@>,<4|4|4|4|@|4|4|4|4|4|4|4|4|4|4|4>:32 CIS1 CIS2))
        +4 (EFID@ EFIT (CTDA#4,<4|@>,4,<4|@>,<4|@>,4,<4|@>,<4|4|4|4|@|4|4|4|4|4|4|4|4|4|4|4>:32 CIS1 CIS2) MNAM@ ANAM@ ZNAM@ EFIF MUID)
        +5 (OBTE:4 (OBTF FULL OBTS#15,1[@],2,?[@,3],[12,<4|4|4|4|@|4|4|4|4>,8]))
        +6 (CTDA#4,<4|@>,4,<4|@>,<4|@>,4,<4|@>,<4|4|4|4|@|4|4|4|4|4|4|4|4|4|4|4>:32 CIS1 CIS2)
        +7 (COCT:4 (CNTO#@,4:8 COED#@,<4|@|4>,4))
        +8 (LVLO#4,@,4:12 COED#@,<4|@|4>,4 (CTDA#4,<4|@>,4,<4|@>,<4|@>,4,<4|@>,<4|4|4|4|@|4|4|4|4|4|4|4|4|4|4|4>:32 CIS1 CIS2))
        component BGSActivityTracker (ATCP:4 (ATAN:1 FULL (DNAM:1 CITC (CTDA#4,<4|@>,4,<4|@>,<4|@>,4,<4|@>,<4|4|4|4|@|4|4|4|4|4|4|4|4|4|4|4>:32 CIS1 CIS2)) (ANAM:1 ATAV ATAF)))
        component BGSAdaptiveTriggerData_Component (WFIR:4 WAIM)
        component BGSAddToInventoryOnDestroy_Component INAM@
        component BGSAnimationGraph_Component (ANAM:1 BNAM CNAM DNAM ENAM)
        component BGSAttachParentArray_Component APPR#[@]
        component BGSCityMapsUsage_Component MOD2:1
        component BGSContactShadowComponent_Component FLCS:20
        component BGSCrowdComponent_Component (CDND:4 CDNS (PRPS#[@,4,<|@>] CITC (CTDA#4,<4|@>,4,<4|@>,<4|@>,4,<4|@>,<4|4|4|4|@|4|4|4|4|4|4|4|4|4|4|4>:32 CIS1 CIS2) STRV FLTV))
        component BGSDestructibleObject_Component (DEST:8 DAMC#[@,4,@] DSDL@ (DSTD#8,@,@,8:24 DSTA (DMDL:1 FLLD DMDS@) DSTF))
        component BGSDisplayCase (DCSD#[@,@,8] DCED)
        component BGSExternalComponentDataSource_Component (EXDC@ (EXDZ:4 (EXCN:1 EXCI@)) (EXAC:4 EXAS:1) EXBS)
        component BGSForcedLocRefType_Component FTYP#[@]
        component BGSFormLinkData_Component (ITMC:4 (FLKW@ FLFM@))
        component BGSKeywordForm_Component (KSIZ:4 KWDA#[@])
        component BGSLinkedVoiceType_Component FCTF@
        component BGSObjectPaletteDefaults_Component OPDS:80
        component BGSObjectWindowFilter_Component (INTV:4 FLTR:1)
        component BGSOverlayDesignatedPlacementInfo_Component DATA#4[@,8]
        component BGSPlanetContentManagerContentProperties_Component (ZNAM:4 YNAM XNAM WNAM VNAM UNAM@ NAM1 NAM2@ NAM3 NAM4 NAM5@ NAM6@ NAM7@ NAM8 NAM9 CITC (CTDA#4,<4|@>,4,<4|@>,<4|@>,4,<4|@>,<4|4|4|4|@|4|4|4|4|4|4|4|4|4|4|4>:32 CIS1 CIS2))
        component BGSPropertySheet_Component PRPS#[@,4,<|@>]
        component BGSQualityUpgrade_Component QUPA#[@]
        component BGSSoundTag_Component STCP@
        component BGSSpaceshipAIActor_Component SAIA@
        component BGSSpaceshipEquipment_Component ESSF:4
        component BGSSpaceshipHullCode_Component HULL:1
        component BGSSpaceshipWeaponBindings_Component SHWB:12
        component BGSSpawnOnDestroy_Component SODA@
        component BGSStoredTraversals_Component STRD#4[44,<@|>,8],4[@,12,4[44,<@|>,8]]:8
        component BGSVehicleConfig (VCSB#[@] VCCD VCMT@ VCTT VWWD#32,@,@,32,@,@,32,@,@,32,@,@,32,@,@,32,@,@,32,@,@,32,@,@,32,@,@,32,@,@ VMRT#24,?[s1,16],8,?[s1,@],8,[s1,4])
        component BGSWorldSpaceOverlay_Component (SNAM:4 PNAM BNAM@)
        component Blueprint_Component (BUO4#[@,@,28] (BODM:4 (BODC:4 (BODS:1 BODV))) BLUF BOID)
        component SurfaceTreePatternSwapInfo_Component DAT2#4[@,5]
        component TESContainer_Component (COCT:4 (CNTO#@,4:8 COED#@,<4|@|4>,4))
        component TESFullName_Component FULL:1
        component TESImageSpaceModifiableForm_Component MNAM@
        component TESPlanetModel_Component (MODL:1 FLLD XMPM MCQP XMSP XLMS)
        component UniqueOverlayList_Component DATA#4[@,8]
        component UniquePatternPlacementInfo_Component DATA#@,16
        component Volumes_Component VLMS:4
        AACT VMAD#scripts +components CNAM DNAM TNAM FNAM FULL DATA@ ENAM
        AAMD +components SNAM
        AAPD +components (AAAP ANAM BNAM RADR WTMX) AAPS (ANAM:1 BNAM RADR WTMX)
        ACHR VMAD#scripts +components XALG NAME@ XLCM XEMI@ XRDS (XRGD XRGB) XRFG@ XPCS@ XLCN@ XLRL@ XIS2 XPLK#@,4:8 (XLKR#@,@:8 XLKT) XEED (XOWN#@,8:12 XRNK) XEZN@ (XWPK GNAM@ HNAM@ INAM JNAM@ LNAM XGOM XWPK) XBPO XGDS XLYR@ XLMS#[@] XHTW XFVC XATR@ XLRT#[@] XHLT XESP#@,4 XATP XSCL DATA MNAM
        ACTI VMAD#scripts OBND ODTY OPDS PTT2#@,@,@,@,@,@,@,@ SNTP@ SNBH@ DEFL@ XALG +components FULL +1 +2 (KSIZ:4 KWDA#[@]) PRPS#[@,4,<|@>] FTYP#[@] NTRM@ PNAM ALSH#32,@,@ ACSH#32,@,@ WMAT WTFM@ ATTX FNAM JNAM INAM RADR +3 NVNM#8,@,<4|@>,4[16],4[21],4[4,@,3],4[6,@],4[12],4[4],4[18],36,?[4[2]],4
        ADDN VMAD#scripts OBND ODTY +components +1 DATA LNAM@ DNAM
        AFFE FNAM NLDT (NNAM@ RNAM@) ANAM@ ENAM@ DNAM@ CNAM@ BNAM@ PNAM@
        ALCH VMAD#scripts OBND ODTY OPDS PTT2#@,@,@,@,@,@,@,@ XALG +components FULL (KSIZ:4 KWDA#[@]) +1 +2 PUSH#32,@,@ PDSH#32,@,@ ETYP@ CUSH#32,@,@ CVPA#[@,8] CDIX DATA ENIT#8,@,36,@,@ DNAM +4
        AMBS +components (ASAS:4 ASAE#32,@,@,4[@],4[@],21,4[@,s4]:73) ASMB WED0#32,@,@
        AMDL +components ANAM
        AMMO VMAD#scripts OBND ODTY SNTP@ SNBH@ DEFL@ XALG PTT2#@,@,@,@,@,@,@,@ +components FULL +1 +2 PUSH#32,@,@ PDSH#32,@,@ (KSIZ:4 KWDA#[@]) DATA DNAM#@,12 ONAM NAM1 FLLD
        ANIO VMAD#scripts XALG +components +1
        AOPF OBND ODTY ODTY OPDS PTT2#@,@,@,@,@,@,@,@ SNTP@ SNBH@ DEFL@ XALG +components OBSV OCCV
        AOPS +components ANAM#1,s4,8,@,12,@,@,7
        AORU VMAD#scripts +components AOR2
        ARMA VMAD#scripts +components BO64 RNAM@ DNAM MOD6 MOD7 NAM0@ NAM1@ NAM2@ NAM3@ NAM4@ NAM5@ NAM6@ NAM7@ MODL@ SNDD@ ONAM@ PNAM@ (MNAM:4 TNAM SNAM VNAM) (BSMP:4 BNAM@)
        ARMO VMAD#scripts OBND ODTY PTT2#@,@,@,@,@,@,@,@ +components FULL BO64 +2 PUSH#32,@,@ PDSH#32,@,@ ETYP@ BIDS@ BAMT@ RNAM@ (KSIZ:4 KWDA#[@]) INRD@ (INDX:2 MODL@) DATA FNAM DAMA#[@,4,<|@>] APPR#[@] +5 STOP AVSG AFSG
        ARTO VMAD#scripts OBND ODTY OPDS XALG PTT2#@,@,@,@,@,@,@,@ +components (KSIZ:4 KWDA#[@]) +1 DNAM ENAM@
        ASPC VMAD#scripts OBND ODTY OPDS +components ASLS#32,@,@ WED0#32,@,@ WED1#32,@,@ AAMB@ AMUS@ BNAM@ AEAR FLTV XTRI BOLV DEVT ASDF
        ASTP VMAD#scripts +components MPRT FPRT MCHT FCHT DATA
        ATMO +components RFDP@
        AVIF VMAD#scripts +components FULL NLDT ANAM NAM0 AVFL NAM1 NAM2 NAM3
        AVMD +components MNAM YNAM TNAM ITMC (LNAM:1 VNAM NNAM) MODT AVMP@
        BIOM FULL (KSIZ:4 KWDA#[@]) SNAM PNAM#[@] RNAM@ (FNAM:1 BNAM GNAM#@,80:84 DNAM) ONAM@ NAM1@ ENAM@ (MNAM:1 INAM@ JNAM) WNAM YNAM UNAM ZNAM@ BIAS@ BIMT@ NAM0@ NNAM@ CNAM BMC1 BMC2 BMC3 TNAM (KNAM@ (KSIZ:4 KWDA#[@])) (LNAM#4,@,@:12) (ANAM#4,@,@:12) (TX00:1) (UX00:1) (VX00:1) (WX00:1) (XX00:1) (YX00:1) TX16 BTPS BDFS EFSD NAM2@ NAM3@ NAM4@
        BMMO VMAD#scripts OBND ODTY OPDS PTT2#@,@,@,@,@,@,@,@ SNTP@ SNBH@ DEFL@ XALG +components +1 (KSIZ:4 KWDA#[@]) +6 KNAM@ LNAM@ LNA2@
        BMOD +components DATA
        BNDS VMAD#scripts OBND ODTY +components DNAM MNAM@
        BOOK VMAD#scripts OBND ODTY PTT2#@,@,@,@,@,@,@,@ DEFL@ XALG +components FULL +1 +2 PUSH#32,@,@ PDSH#32,@,@ (KSIZ:4 KWDA#[@]) FIMD@ DATA DNAM#1,<4|@|@|@>,12 CNAM (ENAM:1 FNAM) INAM@ GNAM@
        BPTD +components +1 (BPTN:1 BPNN BPNT BPD2#7,@,1,@,@,@,@,6 NAM4 ENAM FNAM INAM@ JNAM@ DNAM)
        CAMS VMAD#scripts +components +1 (KSIZ:4 KWDA#[@]) NLDT +6 DATA MNAM@ GNAM
        CELL VMAD#scripts +components FULL DATA XCLC XCLL MHDT LTMP@ XCLW XILS (XCLA:4 XCLD) XCCM@ (XOWN#@,8:12 XRNK) XLCN@ XCWT@ XCWM XBPS#[@,@,8] (XWCN:4 XWCU) XCAS@ XCIM@ XWEM XILL@ XCMO@ (XCGD:1 XCIB) TODD@ (XLKR#@,@:8 XLKT) XEMP XTV2#[44,<@|>,8]
        CHAL +components
        CLAS VMAD#scripts +components FULL ICON PRPS#[@,4,<|@>] DATA
        CLDF +components
        CLFM VMAD#scripts +components FULL CNAM FNAM +6
        CLMT VMAD#scripts +components WLST#[@,4,@] WSLT#[@,4,@] TNAM
        CNDF +components +6 QNAM@ PNAM@
        COBJ VMAD#scripts +components FULL BNAM@ +6 FVPA#[@,4,@] RQPK#[@,8] CNAM@ NNAM SNAM TNAM CUSH#32,@,@ PUSH#32,@,@ PDSH#32,@,@ REPR#[@,4,@] LRNM DATA ANAM@ GNAM@ CVT0@ LRNC@ JNAM@ FNAM#[@] CIFK@ RECF
        COLL VMAD#scripts +components NLDT BNAM FNAM GNAM MNAM CNAM#[@]
        CONT VMAD#scripts OBND ODTY OPDS XALG PTT2#@,@,@,@,@,@,@,@ SNTP@ SNBH@ +components FULL +1 XFLG +7 +2 DATA (KSIZ:4 KWDA#[@]) FTYP#[@] NTRM@ PRPS#[@,4,<|@>] APPR#[@] +5 STOP WED0#32,@,@ WED1#32,@,@ ONAM@
        CPTH +6 ANAM#@,@ DATA SNAM@
        CSTY CSGD CSME CSRA CSCR CSLR CSCV CSFL CSTN CSSG CSSM CSSR CSSA CSSD DATA FNAM TNAM@ UNAM#@,@,@,@,@,@,@,@,@,@,@,@,@,@,@,@,@
        CUR3 +components
        CURV +components
        DEBR +components (DATA:3 MODT)
        DFOB XALG +components DATA@
        DIAL +components FULL PNAM BNAM@ QNAM@ KNAM@ ANAM@ DATA SNAM TIFL#[@] TIFC INOM#[@] INOA#[@]
        DLBR QNAM@ TNAM DNAM SNAM@
        DLVW
        DMGT VMAD#scripts +components FULL DNAM#@,@
        DOBJ DNAM#[4,@]
        DOOR VMAD#scripts OBND ODTY OPDS PTT2#@,@,@,@,@,@,@,@ SNTP@ XALG +components FULL +1 +2 (KSIZ:4 KWDA#[@]) NTRM@ FTYP#[@] PRPS#[@,4,<|@>] DOSH#32,@,@ DCSH#32,@,@ DLSH#32,@,@ FNAM ONAM CNAM DEVT ANAM NVNM#8,@,<4|@>,4[16],4[21],4[4,@,3],4[6,@],4[12],4[4],4[18],36,?[4[2]],4
        DUAL VMAD#scripts OBND ODTY OPDS PTT2#@,@,@,@,@,@,@,@ SNTP@ SNBH@ DEFL@ XALG +components DATA#@,@,@,@,@,4
        EFSH +components ENAM@ DATA DNAM#84,@,@,5 +1
        EFSQ +components
        ENCH VMAD#scripts OBND ODTY +components FULL ENIT#19,@,@ +4
        EQUP VMAD#scripts +components PNAM#[@] DATA ANAM@
        EXPL OBND ODTY OPDS DEFL@ XALG +components FULL +1 MNAM@ ENAM#@,32,@,@,32,@,@,@,@,@,@,64 DAMA#[@,4,<|@>]
        EYES FULL ICON DATA
        FACT VMAD#scripts +components FULL XNAM#@,8:12 DNAM@ DATA CRGR@ CRVA PRIS#[@,@,@,@,@] (RNAM:4 MNAM FNAM INAM) VEND@ VENC@ VENV PLVD#4,<@|@|4|4|@|4|@|4|4|4|4|4|4|4|4|4|@>,8 +3 VTCK@ (CRHR HERD) (CRGP GRPH)
        FFKW +components
        FLOR VMAD#scripts OBND ODTY OPDS PTT2#@,@,@,@,@,@,@,@ +components FULL +1 +2 (KSIZ:4 KWDA#[@]) PRPS#[@,4,<|@>] PNAM ATTX FNAM JNAM PFIG@ PFHS#32,@,@ PFPC APPR#[@] +5 STOP ANAM@ BNAM FMAH FMIH FMAG@ FMIG@ FLXP@ FHLS#32,@,@
        FLST EDID +components FULL LNAM@ (INAM:4 CITC (CTDA#4,<4|@>,4,<4|@>,<4|@>,4,<4|@>,<4|4|4|4|@|4|4|4|4|4|4|4|4|4|4|4>:32 CIS1 CIS2)) ANAM@
        FOGV +components
        FORC +components
        FSTP VMAD#scripts +components DATA@ ANAM
        FSTS VMAD#scripts +components XCNT DATA#?[@],?[@],?[@],?[@],[@]
        FURN VMAD#scripts OBND ODTY OPDS PTT2#@,@,@,@,@,@,@,@ SNTP@ SNBH@ XALG +components FULL +1 +2 (KSIZ:4 KWDA#[@]) PRPS#[@,4,<|@>] FTYP#[@] NTRM@ PNAM ALSH#32,@,@ WTFM@ ATTX FNAM JNAM INAM +7 MNAM GNAM WBDT NAM1@ FTMP@ FNPR:4 XMRK SNAM#[16,@,<|1>,<|3>,<|1>,<|3>] NNAM STOP
        FXPD +components FULL (MNAM:1 MWGT)
        GBFM VMAD#scripts OBND ODTY OPDS +components FLTR ANAM@ STRV:1 +5 STOP STOP NVNM#8,@,<4|@>,4[16],4[21],4[4,@,3],4[6,@],4[12],4[4],4[18],36,?[4[2]],4
        GBFT +components STRV:1
        GCVR VMAD#scripts +components (GNAM@ DNAM) LNAM@ YNAM
        GLOB VMAD#scripts +components FLTV
        GMST EDID XALG DATA
        GPOF +components NNAM DNAM (TNAM:1 (VNAM:1 WNAM GPOD) (VNAM:4 WNAM GPOD)) (VOVS:1 VORV RESN VORN) KWDA#[@]
        GPOG NNAM BNAM:1
        GRAS OBND ODTY OPDS XALG +components +1 DNAM
        GWED VMAD#scripts +components
        HAZD VMAD#scripts OBND ODTY OPDS PTT2#@,@,@,@,@,@,@,@ SNTP@ SNBH@ DEFL@ XALG +components FULL +1 MNAM@ DNAM#32,@,@,@,@,@,40 +6
        HDPT VMAD#scripts +components FULL +1 DATA PNAM HNAM@ NAM2 NAM3 TNAM@ RNAM@ MNAM@ +6
        IDLE +6 DNAM ENAM ANAM#@,@ FNAM GNAM FULL
        IDLM VMAD#scripts OBND ODTY +components (KSIZ:4 KWDA#[@]) (IDLF:1 IDLC IDLT IDLA#[@]) +1 RNAM@ QNAM@ PNAM@
        IMAD
        IMGS RFDP@
        INFO VMAD#scripts +components ENAM TPIC@ DNAM@ GNAM@ (TRDA#@,8:12 TROT#@,4:8 TROI@ NAM1 NAM2 NAM3 NAM4 NAM9 (BNAM@ STRV VCLR@ FLMV@ FLAV@ QUAL DOFT SOFT DPLT SPOR OCOR LVCR (CTDA#4,<4|@>,4,<4|@>,<4|@>,4,<4|@>,<4|4|4|4|@|4|4|4|4|4|4|4|4|4|4|4>:32 CIS1 CIS2) ATAC@ SHRT PLRL DTGT ACEP XNAM) (HNAM HTID FNAM PNAM HNAM) RVSH#32,@,@) +6 RNAM ANAM@ TSCE@ INTV WED0#32,@,@ TIQS NAM0 MODQ@ INAM COCT NAM8@ SCSP@ PERK@
        INGR VMAD#scripts OBND ODTY OPDS PTT2#@,@,@,@,@,@,@,@ SNTP@ SNBH@ DEFL@ XALG +components FULL (KSIZ:4 KWDA#[@]) +1 ETYP@ PUSH#32,@,@ PDSH#32,@,@ DATA ENIT +4
        INNR VMAD#scripts +components UNAM (VNAM:4 (WNAM:1 (KSIZ:4 KWDA#[@]) XNAM YNAM))
        IPCT +components +1 DATA GNAM#[@] HNAM#[@] DODT IDSH#32,@,@ IDP1#32,@,@ IDP3#32,@,@ NAM3@ NAM2@ FNAM INAM
        IPDS +components PNAM#@,@:8 ENAM@
        IRES VMAD#scripts +components FULL (KSIZ:4 KWDA#[@]) CUSH#32,@,@ FNAM@ SNAM ENAM CNAM@ TINC NNAM GNAM NAM1@ NAM2@ NAM3@
        KEYM VMAD#scripts OBND ODTY OPDS PTT2#@,@,@,@,@,@,@,@ XALG FULL +1 +2 CUSH#32,@,@ PUSH#32,@,@ PDSH#32,@,@ (KSIZ:4 KWDA#[@]) FIMD@ CVPA#[@,8] CDIX DATA FLAG NNAM
        KSSM WED0#32,@,@ KNAM@ RSMC (RSMC:4 RSMH#32,@,@)
        KYWD VMAD#scripts +components CNAM DNAM TNAM FNAM DATA@ ENAM FULL
        LAYR VMAD#scripts +components PNAM@ XCLP LODB
        LCRT VMAD#scripts +components CNAM DNAM TNAM FNAM FULL DATA@ ENAM
        LCTN VMAD#scripts +components PRPS#[@,4,<|@>] ACPR#[@,@,8] LCPR#[@,@,8] RCPR#[@] ACUR#[@,@,@] LCUR#[@,@,@] RCUR#[@] ACUN#[@,@,@] LCUN#[@,@,@] RCUN#[@] ACSR#[@,@,@,8] LCSR#[@,@,@,8] RCSR#[@] ACEC#@,[4]:4 LCEC#@,[4]:4 RCEC#@,[4]:4 ACID#[@] LCID#[@] ACEP#[@,@,4] LCEP#[@,@,4] FULL (KSIZ:4 KWDA#[@]) PRPS#[@,4,<|@>] DATA#@,4 PNAM@ NAM1@ FNAM@ MNAM@ RNAM ANAM TNAM NAM0 CNAM XNAM YNAM
        LENS VMAD#scripts +components CNAM DNAM ENAM MNAM XNAM LFSP (DNAM:1 FNAM LFSD)
        LGDI VMAD#scripts OBND ODTY OPDS PTT2#@,@,@,@,@,@,@,@ SNTP@ SNBH@ DEFL@ XALG +components +1 FULL DATA ANAM@ ENAM@ MNAM@ BNAM LNAM +3 CNAM DNAM FNAM KNAM GNAM HNAM INAM JNAM
        LGTM +components DATA DALC
        LIGH VMAD#scripts OBND ODTY OPDS PTT2#@,@,@,@,@,@,@,@ DEFL@ XALG +components +1 +2 (KSIZ:4 KWDA#[@]) PRPS#[@,4,<|@>] FULL DAT2 NAM0 LLSH#32,@,@ LNAM@ FLBD FLRD FLGD LLLD FLAD FVLD
        LMSW VMAD#scripts +components
        LSCR VMAD#scripts +components +6 ICON NNAM@ TNAM@ ONAM ZNAM MOD2
        LTEX VMAD#scripts +components BNAM MNAM@ HNAM QNAM
        LVLB VMAD#scripts OBND ODTY OPDS PTT2#@,@,@,@,@,@,@,@ SNTP@ SNBH@ DEFL@ XALG +components LVLD LVLM LVLF +6 LVLG@ LLCT +8 LLKC#[@,8] +1
        LVLI VMAD#scripts OBND ODTY OPDS PTT2#@,@,@,@,@,@,@,@ SNBH@ DEFL@ XALG +components LVLD LVLM LVLF +6 LVLG@ LLRB@ LLRV@ LLCT +8 LLKC#[@,8] LVSG@ LIMC ONAM LVLL +1 FTYP#[@]
        LVLN VMAD#scripts OBND ODTY OPDS XALG +components XALG LVLD LVLM LVLF +6 LVLG@ LLCT +8 LLKC#[@,8] ONAM +1
        LVLP VMAD#scripts OBND ODTY OPDS PTT2#@,@,@,@,@,@,@,@ XALG +components LVLD LVLM LVLF +6 LVLG@ LLCT (LVLO#4,@,4:12 (CTDA#4,<4|@>,4,<4|@>,<4|@>,4,<4|@>,<4|4|4|4|@|4|4|4|4|4|4|4|4|4|4|4>:32 CIS1 CIS2)) +1 FTYP#[@]
        LVSC VMAD#scripts +components LVLD LVLM LVLF +6 LVLG@ LLCT (LVLO#4,@,4:12 (CTDA#4,<4|@>,4,<4|@>,<4|@>,4,<4|@>,<4|4|4|4|@|4|4|4|4|4|4|4|4|4|4|4>:32 CIS1 CIS2))
        LVSP VMAD#scripts OBND ODTY OPDS PTT2#@,@,@,@,@,@,@,@ SNTP@ SNBH@ DEFL@ XALG +components LVLD LVLM LVLF LLCT LVLO#4,@,4:12
        MAAM +components SNAM
        MATT +components PNAM@ MNAM CNAM BNAM FNAM HNAM@ ANAM FLLD
        MESG VMAD#scripts +components FULL INAM@ QNAM@ ICON DNAM TNAM SNAM BNAM NNAM (ITXT:1 IBIN (CTDA#4,<4|@>,4,<4|@>,<4|@>,4,<4|@>,<4|4|4|4|@|4|4|4|4|4|4|4|4|4|4|4>:32 CIS1 CIS2) DODT@)
        MGEF VMAD#scripts +components FULL MDOB@ (KSIZ:4 KWDA#[@]) DATA#<@|@|@|@|@|@|@|@|@|@|@|@>,@,@,@,@,@,@,@,@,@,@,@,@,@,<@|@>,@,@,<@|@>,64 ESCE@ ESSH#33,@,@:41 DNAM +6
        MISC VMAD#scripts OBND ODTY OPDS PTT2#@,@,@,@,@,@,@,@ SNTP@ SNBH@ XALG +components FULL +1 +2 CUSH#32,@,@ PUSH#32,@,@ PDSH#32,@,@ (KSIZ:4 KWDA#[@]) FIMD@ CVPA#[@,8] CDIX DATA FLAG NNAM
        MOVT MNAM SPED LNAM KNAM INTV BOLV
        MRPH VMAD#scripts +components TMPP TCMP BMPP MOBC
        MSTT VMAD#scripts OBND ODTY OPDS PTT2#@,@,@,@,@,@,@,@ SNTP@ SNBH@ DEFL@ XALG +components PTT2#@,@,@,@,@,@,@,@ FULL +1 +2 (KSIZ:4 KWDA#[@]) PRPS#[@,4,<|@>] DATA MSLS#32,@,@ MSMO
        MTPT +components
        MUSC VMAD#scripts +components FNAM PNAM WNAM VNAM UNAM TNAM#[@]
        MUST VMAD#scripts +components CNAM FLTV DNAM MTSH#32,@,@ FNAM MSTF +3 SNAM#[@]
        NAVI NVER NVMI#@,20,4[@],4[@],4[4,@],4[4,@,@,40,@,@],1,<|24,4[6],4[12]>,4,@,<4|@>,1,4[4]:58 NVPP#4[4[@]],4[@,4]
        NAVM VMAD#scripts +components NVNM#8,@,<4|@>,4[16],4[21],4[4,@,3],4[6,@],4[12],4[4],4[18],36,?[4[2]],4 MNAM#[@,2[2]]
        NOCM ((INDX:4 DATA INTV) NAM1)
        NOTE VMAD#scripts OBND ODTY OPDS PTT2#@,@,@,@,@,@,@,@ SNTP@ SNBH@ DEFL@ XALG +components FULL +1 PUSH#32,@,@ PDSH#32,@,@ DNAM DATA SNAM#<4|@|@|@> PNAM
        NPC_ VMAD#scripts OBND ODTY OPDS PTT2#@,@,@,@,@,@,@,@ SNTP@ SNBH@ DEFL@ XALG +components ACBS SNAM#@,1:5 INAM@ VTCK@ TPLT@ LTPT@ LTPC@ TPTA#@,@,@,@,@,@,@,@,@,@,@,@,@,@,@ RNAM@ SPLO@ +2 WNAM@ ATKR@ (ATKD#8,@,36:48 ATKE ATKW@ ATKS@ ATKT) SPOR@ OCOR@ GWOR@ ECOR@ FCPL@ RCLR@ RPLD@ RPLI@ (PRKZ:4 PRKR#@,1:5) PRPS#[@,4,<|@>] FTYP#[@] NTRM@ +7 AIDT PKID@ RDSA#[8,@,4,@,@,@,@,@,20,@,@,@,8,@] FLEE#@,@,@,12 (KSIZ:4 KWDA#[@]) APPR#[@] +5 STOP CNAM@ FULL SHRT LNAM DATA DNAM PNAM@ ZNAM@ NAM5 NAM6 NAM4 MWGT (CS3H:4 (CS3K@ CS3S#32,@,@) CS3F CS3E) CSCR@ QSTA@ BNAM@ DOFT@ SOFT@ DPLT@ CRIF@ HEFA@ EDCT (MNAM:4 TNAM QNAM VNAM NNAM INTV) MRSV (FMSI:4 FMRS) (FMRI:4 (FMRG:1 FMRS)) (BMPN:1 BMPV) ATTX STON HCOL FHCL BCOL ECOL JCOL TETC PRON ONA2#4,<|1>,<|16>,<|4>,<|4,@>,<|16>,<|24>,<|@,32,@,@,32,@,@,@,@,@,10>,<|29>
        OMOD VMAD#scripts +components FULL +1 XFLG DATA#10,s4,2,@,4[@],4,?[@,3],[12,<4|4|4|4|@|4|4|4|4>,8] MNAM#[@] FNAM#[@] LNAM@ NAM1 FLTR NAM2@ NAM3@
        OSWP VMAD#scripts +components (KNAM@ VNAM@)
        OTFT VMAD#scripts +components INAM#[@]
        OVIS (INDX@ DATA)
        PACK VMAD#scripts +components PKDT PSDT +6 (IDLF:1 IDLC IDLT IDLA#[@]) CNAM@ QNAM@ FLAV@ PKCU#4,@,4 ((ANAM:1 (CNAM) (PLDT#4,<@|@|4|4|@|4|@|4|4|4|4|4|4|4|4|4|@>,8:16) (PTDA#4,<@|@|4|@|4|4|4|@|4|4>,4:12 CITC (CTDA#4,<4|@>,4,<4|@>,<4|@>,4,<4|@>,<4|4|4|4|@|4|4|4|4|4|4|4|4|4|4|4>:32 CIS1 CIS2)) (STSC@)) (UNAM:1 BNAM PNAM)) XNAM (ANAM:1 NNAM CITC (CTDA#4,<4|@>,4,<4|@>,<4|@>,4,<4|@>,<4|4|4|4|@|4|4|4|4|4|4|4|4|4|4|4>:32 CIS1 CIS2) PRCB PNAM FNAM PKC2:1 PFO2:16) (UNAM:1 BNAM PNAM) (POBA INAM@ PDTO#4,<@|z>:8) (POEA INAM@ PDTO#4,<@|z>:8) (POCA INAM@ PDTO#4,<@|z>:8)
        PARW +components VMAD#scripts XALG NAME@ XEMI@ (XRGD XRGB) XRFG@ XPCS@ XIS2 (XLKR#@,@:8 XLKT) (XOWN#@,8:12 XRNK) XEZN@ XLYR@ XHTW XLRT#[@] XESP#@,4 XATP XLRL@ XSCL DATA XLTW MNAM
        PBAR +components VMAD#scripts XALG NAME@ XEMI@ (XRGD XRGB) XRFG@ XPCS@ XIS2 (XLKR#@,@:8 XLKT) (XOWN#@,8:12 XRNK) XEZN@ XLYR@ XHTW XLRT#[@] XESP#@,4 XATP XLRL@ XSCL DATA XLTW MNAM
        PBEA +components VMAD#scripts XALG NAME@ XEMI@ (XRGD XRGB) XRFG@ XPCS@ XIS2 (XLKR#@,@:8 XLKT) (XOWN#@,8:12 XRNK) XEZN@ XLYR@ XHTW XLRT#[@] XESP#@,4 XATP XLRL@ XSCL DATA XLTW MNAM
        PCBN +components NAM1 NAM2 NAM3@ NAM4@ NAM5 PCCB@ CITC +6 KWDA#[@] PRTN@ PRVN@
        PCCN +components PCCC@ IOVR KWDA#[@] PRTN@ PRVN@
        PCMT +components NAM1 NAM2 NAM5 PCCB@ CITC +6 KWDA#[@]
        PCON +components VMAD#scripts XALG NAME@ XEMI@ (XRGD XRGB) XRFG@ XPCS@ XIS2 (XLKR#@,@:8 XLKT) (XOWN#@,8:12 XRNK) XEZN@ XLYR@ XHTW XLRT#[@] XESP#@,4 XATP XLRL@ XSCL DATA XLTW MNAM
        PDCL VMAD#scripts OBND ODTY OPDS PTT2#@,@,@,@,@,@,@,@ SNTP@ SNBH@ DEFL@ XALG +components DODT@ DATA
        PERK VMAD#scripts FULL DATA TNAM@ UNAM@ GNAM (PRRK (PRKE:3 DATA#<@,2|@|3> (PRKC:1 (CTDA#4,<4|@>,4,<4|@>,<4|@>,4,<4|@>,<4|4|4|4|@|4|4|4|4|4|4|4|4|4|4|4>:32 CIS1 CIS2)) (EPFT:1 EPFB EPF2 EPF3 EPFD#<|4|8|@|@|@|z|z|@,4|@>) PRKF) (CTDA#4,<4|@>,4,<4|@>,<4|@>,4,<4|@>,<4|4|4|4|@|4|4|4|4|4|4|4|4|4|4|4>:32 CIS1 CIS2) (ATCP:4 (ATAN:1 FULL (DNAM:1 CITC (CTDA#4,<4|@>,4,<4|@>,<4|@>,4,<4|@>,<4|4|4|4|@|4|4|4|4|4|4|4|4|4|4|4>:32 CIS1 CIS2)) (ANAM:1 ATAV ATAF))) PRUC PRRF) RNAM@
        PERS DATA DAT2#[@,8]
        PFLA +components VMAD#scripts XALG NAME@ XEMI@ (XRGD XRGB) XRFG@ XPCS@ XIS2 (XLKR#@,@:8 XLKT) (XOWN#@,8:12 XRNK) XEZN@ XLYR@ XHTW XLRT#[@] XESP#@,4 XATP XLRL@ XSCL DATA XLTW MNAM
        PGRE +components VMAD#scripts XALG NAME@ XEMI@ (XRGD XRGB) XRFG@ XPCS@ XIS2 (XLKR#@,@:8 XLKT) (XOWN#@,8:12 XRNK) XEZN@ XLYR@ XHTW XLRT#[@] XESP#@,4 XATP XLRL@ XSCL DATA XLTW MNAM
        PHZD +components VMAD#scripts XALG NAME@ XEMI@ (XRGD XRGB) XRFG@ XPCS@ XIS2 (XLKR#@,@:8 XLKT) (XOWN#@,8:12 XRNK) XEZN@ XLYR@ XHTW XLRT#[@] XESP#@,4 XATP XLRL@ XSCL DATA XLTW MNAM
        PKIN VMAD#scripts OBND ODTY OPDS PTT2#@,@,@,@,@,@,@,@ SNTP@ SNBH@ XALG +components FLTR OPDS CNAM@ VNAM FNAM (KSIZ:4 KWDA#[@]) FTYP#[@] PRPS#[@,4,<|@>] NTRM@ MOLM#2[@] FULL
        PLYR PLYR@
        PMFT +components FULL +6 FNAM HNAM INAM@
        PMIS +components VMAD#scripts XALG NAME@ XEMI@ (XRGD XRGB) XRFG@ XPCS@ XIS2 (XLKR#@,@:8 XLKT) (XOWN#@,8:12 XRNK) XEZN@ XLYR@ XHTW XLRT#[@] XESP#@,4 XATP XLRL@ XSCL DATA XLTW MNAM
        PNDT +components CNAM#[16,@] EOVR#[16,@,1] PPBD#@,8,@,4[@],4[@],8,?[@,@,1],4[16]:36 FNAM@ GNAM (BDST ANAM XEMP CNAM DNAM ENAM FNAM GNAM HNAM INAM#@,12 KNAM NNAM BDED) TEMP DENS PHLA RSCS
        PROJ VMAD#scripts OBND ODTY OPDS PTT2#@,@,@,@,@,@,@,@ SNTP@ SNBH@ DEFL@ XALG +components FULL +1 +2 DATA PROD#16,@,@,8,@,12,@,16,@,@,1,@,s4,9,s4,16 (NAM1:1 FLLD) PRAS#32,@,@ PRCS#32,@,@ PRDS#32,@,@ VNAM NAM3@
        PSDC
        PTST
        QUST VMAD#scripts +components FULL DNAM QTYP@ FTYP@ ENAM LNAM@ QTLM@ QSRC@ QDUP#[@] QTGL@ FLTR NAM3 +6 NEXT +6 (INDX:4 (QSDT:1 (CTDA#4,<4|@>,4,<4|@>,<4|@>,4,<4|@>,<4|4|4|4|@|4|4|4|4|4|4|4|4|4|4|4>:32 CIS1 CIS2) NAM2 SCFC CNAM ((QSRD:4 (QRXP@ QRCR@ QRRD#@,4:8 (CTDA#4,<4|@>,4,<4|@>,<4|@>,4,<4|@>,<4|4|4|4|@|4|4|4|4|4|4|4|4|4|4|4>:32 CIS1 CIS2)) QSRD) NAM1@))) (QOBJ:2 FNAM NNAM (QSTA#8,<|@>:8 (CTDA#4,<4|@>,4,<4|@>,<4|@>,4,<4|@>,<4|4|4|4|@|4|4|4|4|4|4|4|4|4|4|4>:32 CIS1 CIS2))) ANAM (ALST:4 ALID FNAM ALFG ALLR ALFI ALFR@ (ALUA@) (ALUB@) (ALFA:4 ALRT@) (ALEQ@ ALEA) (ALCO@ ALCA ALCL) (ALCM:4 ALCA) ALCS:4 ALCC:4 (ALFE:4 ALFD) (ALNA:4 ALNT ALNR@) (CTDA#4,<4|@>,4,<4|@>,<4|@>,4,<4|@>,<4|4|4|4|@|4|4|4|4|4|4|4|4|4|4|4>:32 CIS1 CIS2) (KSIZ:4 KWDA#[@]) (COCT:4 (CNTO#@,4:8 COED#@,<4|@|4>,4)) SPOR@ OCOR@ GWOR@ ECOR@ ALLA#[@,4] ALDN@ ALDI@ ALFV@ ALSP@ ALFC@ ALPC@ SCCM VTCK@ ALTM@ ALED) (ALLS:4 ALID FNAM ALFG ALFI ALFL@ (ALFA:4 KNAM@) (ALEQ@ ALEA) (ALFE:4 ALFD) (CTDA#4,<4|@>,4,<4|@>,<4|@>,4,<4|@>,<4|4|4|4|@|4|4|4|4|4|4|4|4|4|4|4>:32 CIS1 CIS2) (ALPS (CTDA#4,<4|@>,4,<4|@>,<4|@>,4,<4|@>,<4|4|4|4|@|4|4|4|4|4|4|4|4|4|4|4>:32 CIS1 CIS2) LNAM@) ALCC ALSY ALPN ALKF@ ALDN@ ALED) (ALCS:4 ALMI ALAM ALED (ALST:4 ALID FNAM ALFG ALLR ALFI ALFR@ (ALUA@) (ALUB@) (ALFA:4 ALRT@) (ALEQ@ ALEA) (ALCO@ ALCA ALCL) (ALCM:4 ALCA) ALCS:4 ALCC:4 (ALFE:4 ALFD) (ALNA:4 ALNT ALNR@) (CTDA#4,<4|@>,4,<4|@>,<4|@>,4,<4|@>,<4|4|4|4|@|4|4|4|4|4|4|4|4|4|4|4>:32 CIS1 CIS2) (KSIZ:4 KWDA#[@]) (COCT:4 (CNTO#@,4:8 COED#@,<4|@|4>,4)) SPOR@ OCOR@ GWOR@ ECOR@ ALLA#[@,4] ALDN@ ALDI@ ALFV@ ALSP@ ALFC@ ALPC@ SCCM VTCK@ ALTM@ ALED)) GNAM@ SNAM (QMTY@ QMSU (QMDT:1 QMDP QMDS) (KSIZ:4 KWDA#[@])) SCCM
        RACE VMAD#scripts XALG +components FULL SPLO@ WNAM@ BO64 (KSIZ:4 KWDA#[@]) PRPS#[@,4,<|@>] APPR#[@] GNAM@ DAT2#140,@,@,@,69 ((MNAM ANAM FLLD NAM5 NAM6 DNAM) (FNAM ANAM FLLD NAM5 NAM6 DNAM)) MTNM:1 VTCK#[@] PNAM UNAM (ATKD#8,@,36:48 ATKE ATKW@ ATKS@ ATKT) (NAM1 (MNAM INDX FLLD) (FNAM INDX FLLD)) ENAM@ NAM3 NAM4@ (WED0#32,@,@:40 WED1#32,@,@) NAME:1 RBPC#64*[@] (MTYP@ SPED) VNAM (QNAM@ ZNAM) UNWP@ WKMV@ SWMV@ FLMV@ SNMV@ ((MNAM (NAM0 NNAM RPRM@ (MPGN:1 MPGM:1) (FMRI:4 FMRU FMRN FMRS (FMSR:4 FMRU FMRN)) FDDS (FDSI:4 FDSL)) BSTT HSTT FCTP FSTT) (FNAM (NAM0 NNAM RPRF@ (MPGN:1 MPGM:1) (FMRI:4 FMRU FMRN FMRS (FMSR:4 FMRU FMRN)) FDDS (FDSI:4 FDSL)) BSTT HSTT FCTP FSTT)) NAM8@ RNAM@ SRAC@ (SADD@ SAKD@ SGNM SAPT:1 STKD@ SRAF) PTOP NTOP QSTI@ ((MNAM (INDX:4 HEAD@) BNAM@) (FNAM (INDX:4 HEAD@) BNAM@)) (MSSS:4 (MSSI:4 MSSA@)) SNAM
        REFR VMAD#scripts XALG +components NAME@ XVL2#8,@,@,69 XALD XSAD#@,13 XLCM XACT XPRM XVOI (XDTS:1 XDTF) XEMI@ XLIG XRDS ((XCZR@) (XCZC@) XCZA) (XWCN:4 XWCU) (XPRD:4 XPPA INAM@ PDTO#4,<@|z>:8) (XRGD XRGB) XTEL#@,28,@ XTNM@ XRFG@ XPCK@ XBPO XSL1#4[@,4[8]] XPCS@ XLCN@ XLRL@ (XPDD:16 XPDO#[@]) XCDD XIS2 XLGD XCOL#4,@ XPLK#@,4:8 (XLKR#@,@:8 XLKT) XLIB@ XCNT XFLG XLFD (XMRK FNAM FULL TNAM VNAM UNAM VISI) XLLD XLVD XRFE XEED (XOWN#@,8:12 XRNK) XLRD XLBD XLSM XLCD:12 XLMS#[@] XEZN@ XGDS (XWPK GNAM@ HNAM@ INAM JNAM@ LNAM XGOM XWPK) XLOC#4,@,8 XPPS#[@,4,<|@>] XLYR@ XHTW XFVC BOLV XBSD XATR@ XLRT#[@] XHLT TODD@ XESP#@,4 XTV2#[44,<@|>,8] XNDP#@,4 XATP XSCL ONAM XLTW DATA MNAM
        REGN RCLR (RPLI:4 RPLD) (RDAT:8 RDWT#[@,4,@])
        RELA VMAD#scripts +components DATA#@,@,4,@
        REVB VMAD#scripts +components RABG ANAM
        RFGP VMAD#scripts +components NNAM RNAM@ PNAM@ LNAM@ MNAM
        RSGD +components (RNAM@ DNAM)
        RSPJ +components FULL BNAM@ +6 FVPA#[@,4,@] RQPK#[@,4,@] CNAM@ NNAM SNAM TNAM KNAM@ RNAM@
        SCCO QNAM@ (SNAM@ XNAM) VNAM
        SCEN VMAD#scripts FNAM (HNAM NAM0 (CTDA#4,<4|@>,4,<4|@>,<4|@>,4,<4|@>,<4|4|4|4|@|4|4|4|4|4|4|4|4|4|4|4>:32 CIS1 CIS2) NEXT (CTDA#4,<4|@>,4,<4|@>,<4|@>,4,<4|@>,<4|4|4|4|@|4|4|4|4|4|4|4|4|4|4|4>:32 CIS1 CIS2) NEXT WNAM FNAM SCQS SPMV HNAM) (ALID:4 LNAM DNAM) (ANAM:2 NAM0 SNOT ALID INAM FNAM SNAM ENAM (DATA@ DMAX DMIN (HNAM HTID FNAM PNAM HNAM) VENC@ WED0#32,@,@) PNAM@ (SNAM:4 SCQS TNAM HNAM INTV) (WED0#32,@,@:40 (HNAM HTID FNAM PNAM HNAM) DTGT (ESCE@ PPST@ PNST@ PASP@ PAPI PAPN PAQO ESCS@) (ATTR:4 ACBS) JAIL) (((LCEP@) (STSC@) (INTT:2) (ACTV:2) SSPN CITC (CTDA#4,<4|@>,4,<4|@>,<4|@>,4,<4|@>,<4|4|4|4|@|4|4|4|4|4|4|4|4|4|4|4>:32 CIS1 CIS2)) HTID) (DATA@ WED0#32,@,@ WED1#32,@,@ VENC@) (DNAM NVCI ALLA REPL@ HNAM VCLR VNML FLMV) (CNAM@ ALLA@ REPL@ HNAM VCLR LVCR BTXT ATXT VTXT MPCD AIDT VNAM (CTDA#4,<4|@>,4,<4|@>,<4|@>,4,<4|@>,<4|4|4|4|@|4|4|4|4|4|4|4|4|4|4|4>:32 CIS1 CIS2) XNAM) (REPL@ HNAM VCLR BTXT FLMV WED0#32,@,@ (CTDA#4,<4|@>,4,<4|@>,<4|@>,4,<4|@>,<4|4|4|4|@|4|4|4|4|4|4|4|4|4|4|4>:32 CIS1 CIS2) BIPL@ LVLO) (BNAM@ STRV VCLR@ FLMV@ FLAV@ QUAL DOFT SOFT DPLT SPOR OCOR LVCR (CTDA#4,<4|@>,4,<4|@>,<4|@>,4,<4|@>,<4|4|4|4|@|4|4|4|4|4|4|4|4|4|4|4>:32 CIS1 CIS2) ATAC@ SHRT PLRL DTGT ACEP XNAM) (TNAM:4 SNAM (UNAM:4 LNAM CNAM) (UNAM:4 LNAM CNAM@) (UNAM:4 LNAM CNAM) (UNAM:4 LNAM CNAM)) ANAM) PNAM@ INAM VNAM +6 SCQS NNAM TNAM@ BOLV XNAM SCPI JNAM SCPP@ (SCSP SPMA#[@] SPEX#[@] SPRK SPRW SPRP SPDF SPPQ SPKW#[@] SPKY#[@] SPPK#[@]) DEVT
        SCOL VMAD#scripts OBND ODTY SNTP@ +components +1 FULL FLTR (ONAM#@,4:8 DATA)
        SCRL VMAD#scripts OBND ODTY +components FULL (KSIZ:4 KWDA#[@]) MDOB@ ETYP@ PUSH#32,@,@ PDSH#32,@,@ +1 DATA SPIT#23,@ +4
        SDLT +components ITMC (DAMA@ ACTV@)
        SECH VMAD#scripts OBND ODTY OPDS PTT2#@,@,@,@,@,@,@,@ SNTP@ SNBH@ DEFL@ XALG +components NNAM ECHL#32,@,@ ((ECHO) (ECHD) ECTE ECSH#32,@,@ ANAM BNAM CNAM DNAM ENAM NNAM (CTDA#4,<4|@>,4,<4|@>,<4|@>,4,<4|@>,<4|4|4|4|@|4|4|4|4|4|4|4|4|4|4|4>:32 CIS1 CIS2) ECHE)
        SFBK +components ANAM DNAM ENAM FNAM GNAM (HNAM:2 INAM JNAM KNAM) WHGT NAM0 NAM1 NAM2 NAM3 NAM4 NAM5@
        SFPC ENAM@ (BNAM:1 CNAM) DNAM
        SFPT +components CNAM@ BNAM#16*[16*[@]] FNAM#16*[16*[@]] GNAM EFRM#16*[16*[@]] EORI DNAM#[@]
        SFTR +components CNAM DNAM ENAM#65536*[@] ENAM#65536*[@] (FNAM#65536*[@]:262144 GNAM) NAM1
        SMBN PNAM@ SNAM@ CITC +6 DNAM XNAM
        SMEN PNAM@ SNAM@ CITC +6 DNAM XNAM ENAM
        SMQN PNAM@ SNAM@ CITC +6 DNAM XNAM MNAM HNAM QNAM (NNAM@ RNAM)
        SOUN VMAD#scripts OBND ODTY XALG +components (KSIZ:4 KWDA#[@]) SMLS#32,@,@ DEVT
        SPCH VMAD#scripts +components SPWI SPLO SRAN SGEN SPQU@ (KSIZ:4 KWDA#[@]) SPMA#[@] DIFF
        SPEL VMAD#scripts OBND ODTY +components FULL (KSIZ:4 KWDA#[@]) MDOB@ ETYP@ PUSH#32,@,@ PDSH#32,@,@ SPIT#23,@ +4
        SPGD VMAD#scripts +components DATA MNAM
        STAG VMAD#scripts +components STMS (STAE:1 STAD#32,@,@)
        STAT VMAD#scripts OBND ODTY OPDS PTT2#@,@,@,@,@,@,@,@ SNTP@ SNBH@ DEFL@ XALG +components FTYP#[@] +1 PRPS#[@,4,<|@>] FULL DNAM STLS#32,@,@ NVNM#8,@,<4|@>,4[16],4[21],4[4,@,3],4[6,@],4[12],4[4],4[18],36,?[4[2]],4
        STBH +components (ENAM:4 PNAM@ CITC (CTDA#4,<4|@>,4,<4|@>,<4|@>,4,<4|@>,<4|4|4|4|@|4|4|4|4|4|4|4|4|4|4|4>:32 CIS1 CIS2) UNAM@ VNAM@)
        STDT +components (KSIZ:4 KWDA#[@]) ANAM BNAM ONAM DNAM ENAM SNAM@ PNAM@ HNAM@ WED0#32,@,@
        STMP +components PTT2#@,@,@,@,@,@,@,@ PNAM@ HNAM@ ENAM#4,@,32:40 (ONAM:4 TNAM) BNAM GNAM INAM STPT (CNAM:1 (RNAM@ SNAM:4))
        STND VMAD#scripts OBND ODTY OPDS PTT2#@,@,@,@,@,@,@,@ SNTP@ SNBH@ DEFL@ XALG +components +1 (KSIZ:4 KWDA#[@]) CNAM FNAM SNST NNAM@ (FLTV:4 FLTV FLTV) ANAM@
        SUNP RFDP@
        TACT VMAD#scripts OBND ODTY OPDS PTT2#@,@,@,@,@,@,@,@ SNTP@ SNBH@ DEFL@ XALG +components FULL +1 +2 (KSIZ:4 KWDA#[@]) PRPS#[@,4,<|@>] FTYP#[@] NTRM@ PNAM ALSH#32,@,@ ACSH#32,@,@ FNAM JNAM INAM RADR +3 NVNM#8,@,<4|@>,4[16],4[21],4[4,@,3],4[6,@],4[12],4[4],4[18],36,?[4[2]],4 VNAM@
        TDED
        TERM VMAD#scripts OBND ODTY OPDS PTT2#@,@,@,@,@,@,@,@ SNTP@ SNBH@ DEFL@ XALG +components DNAM@ NAM1 FULL +1 +2 (KSIZ:4 KWDA#[@]) PRPS#[@,4,<|@>] FTYP#[@] NTRM@ PNAM ALSH#32,@,@ ACSH#32,@,@ WTFM@ ATTX FNAM JNAM RADR +3 MNAM GNAM WBDT FTMP@ FNPR:4 XMRK SNAM#[16,@,<|1>,<|3>,<|1>,<|3>] STRV:1 +5 STOP
        TMLM VMAD#scripts FULL TMVT DNAM SNAM INAM (BSIZ:4 (BTXT:1 (CTDA#4,<4|@>,4,<4|@>,<4|@>,4,<4|@>,<4|4|4|4|@|4|4|4|4|4|4|4|4|4|4|4>:32 CIS1 CIS2) TPLT)) (ISIZ:4 (ITXT:1 ISTX ISET ITID XLOC#4,@,8 (UNAM:1) (TNAM@) (BNAM@) (CTDA#4,<4|@>,4,<4|@>,<4|@>,4,<4|@>,<4|4|4|4|@|4|4|4|4|4|4|4|4|4|4|4>:32 CIS1 CIS2)))
        TODD +components
        TRAV VMAD#scripts +components DNAM
        TRNS +components DATA BNAM ENAM
        TXST VMAD#scripts OBND ODTY OPDS +components (TX00:1 TX01 TX08 TX09 TX17 TX19) DODT DNAM MNAM
        VOLI +components
        VTYP VMAD#scripts +components DNAM ANAM@ PNAM
        WATR VMAD#scripts +components FULL ANAM FNAM WASH#32,@,@ XNAM@ YNAM@ INAM@ DATA DNAM GNAM NAM0 NAM1 ENAM@ HNAM@ JNAM@ LNAM@ MNAM@ QNAM@ UNAM@
        WBAR +components ZNAM
        WEAP VMAD#scripts OBND ODTY OPDS PTT2#@,@,@,@,@,@,@,@ XALG +components FULL +1 +2 ETYP@ BIDS@ BAMT@ PUSH#32,@,@ PDSH#32,@,@ (KSIZ:4 KWDA#[@]) INRD@ APPR#[@] +5 STOP NNAM@ BNAM WAIM#4,@,@,2,@,@,@,9 WAM2#@,4,@,@,@,3 WAUD#32,@,@,32,@,@,32,@,@,32,@,@,32,@,@,32,@,@,32,@,@,8 WTUR WCHG WDMG#20,@,2,@,@,28 DAMA#[@,4,<|@>] WFIR WFLG WGEN#20,@ WABB WMEL QNAM#@,9,@,7,@,4,@ WRLO WVAR (MOD4:1 MO4C FLLD MO4S) WVIS#12,@,4,@ WTRM
        WKMF WMTI WMKA#[@] WMSS (WMSI:2 WMSD#32,@,@,4[32])
        WRLD +components RNAM#4,4[@,4]:8 MHDT FULL WCTR XLCN@ BNAM@ (WNAM@ PNAM) CNAM@ NAM2@ NAM7 (NAM3@ NAM4) DNAM ICON MNAM ONAM NAMA DATA FNAM (NAM5:1 NAM6) (NAM0:8 NAM9) ZNAM@ WAMB@ XEMP XWEM GNAM LNAM@ (XCLW WHGT) HNAM (WLEV:4 WLEV) OFST CLSZ
        WTHR (KSIZ:4 KWDA#[@]) LNAM MNAM@ NNAM@ CLDC@ (RNAM:32 QNAM) PNAM JNAM NAM0 NAM4 FNAM DATA NAM1 (WSLS:4 WSLD#32,@,@,4:44) TNAM@ IMSP#@,@,@,@,<|@>,<|@>,<|@>,<|@> HNAM#@,@,@,@,@,@,@,@ (DALC:24 DALC DALC DALC DALC DALC DALC DALC) +1 GNAM@ UNAM#@,4,@,<|4>,<|8> VNAM WNAM
        WTHS +components RFDP@ +6
        WWED VMAD#scripts +components WSED CNAM@ WTED
        ZOOM +components ZNAM#@,31
        """;
}
