using AutoMapper;
using OZE.Application.Helpers;
using OZE.Common.Models;
using OZE.Domain.Entities;

namespace OZE.Application.MappingProfiles
{
    public class BaseMappingObject : Profile
    {
        public BaseMappingObject()
        {
            CreateMap<UserRefreshToken, UserRefreshTokenDTO>().ReverseMap();
            // Variants are added by hand, only when the manager list asks for them
            CreateMap<Service, ServiceDto>()
                .ForMember(dest => dest.Variants, opt => opt.Ignore())
                .ForMember(dest => dest.Website, opt => opt.MapFrom(src => ServiceWebsite.ToDto(src)))
                .ForMember(dest => dest.SessionTemplate, opt => opt.MapFrom(src => ServiceSessionTemplate.Read(src.SessionTemplate)))
                .ReverseMap()
                .ForMember(dest => dest.Variants, opt => opt.Ignore())
                .ForMember(dest => dest.SessionTemplate, opt => opt.Ignore());
            CreateMap<CreateServiceRequest, Service>();
            CreateMap<UpdateServiceRequest, Service>();
            CreateMap<ServiceVariant, ServiceVariantDto>()
                .ForMember(dest => dest.SessionTemplate, opt => opt.MapFrom(src => ServiceSessionTemplate.Read(src.SessionTemplate)));
            CreateMap<Patient, PatientDto>();
            CreateMap<Patient, PatientDetailDto>()
                .ForMember(dest => dest.TotalAppointments, opt => opt.MapFrom(src => src.Appointments.Count));
            CreateMap<CreatePatientRequest, Patient>();
            CreateMap<UpdatePatientRequest, Patient>();
            CreateMap<PatientMedicalProfile, PatientMedicalProfileDto>();
            CreateMap<CreateMedicalProfileRequest, PatientMedicalProfile>();
            CreateMap<Room, RoomResponse>();
        }
    }
}
